using Microsoft.Data.SqlClient;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using TradingMcp.Audit;
using TradingMcp.Auth;
using TradingMcp.Rag;
using TradingMcp.Repository;

namespace TradingMcp;

internal static class McpServerApplication
{
    private const string UserSecretsHint = "From the repository root, run: dotnet user-secrets set \"ConnectionStrings:Trading\" \"<connection string>\" --project McpServer";
    internal const int MaxRequestBodyBytes = 64 * 1024;
    private const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        var configuration = builder.Configuration;
        var envFilePath = UseEnvFileInDevelopment(builder);
        var connectionString = RequireConnectionString(configuration);
        var useEntra = UsesEntraAuthentication(configuration);

        // MCP tool calls are a few hundred bytes. Reject anything bigger than 64 KB before it's even parsed,
        // instead of Kestrel's default of 30 MB.
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = MaxRequestBodyBytes);

        ExportLogsWithOpenTelemetry(builder);

        builder.Services.AddSingleton<Func<SqlConnection>>(_ => () => new SqlConnection(connectionString));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton<ITradingRepository>(services =>
        {
            var http = services.GetRequiredService<IHttpContextAccessor>();
            return new TradingRepository(services.GetRequiredService<Func<SqlConnection>>(), () => http.HttpContext?.User);
        });
        builder.Services.AddSingleton<IAuditService, AuditService>();
        // The embedding model the data generator downloads. Loaded on the first KYC search, not at startup, so the
        // server runs without it. Found in .cache at the repository root, whichever folder the server starts in.
        builder.Services.AddSingleton<ITextEmbedder>(new TextEmbedder(
            configuration["Embeddings:ModelDirectory"] ?? TextEmbedder.FindModelDirectory(Directory.GetCurrentDirectory())));
        if (useEntra)
        {
            builder.Services.AddEntraAuth(configuration);
        }
        else
        {
            builder.Services.AddSingleton(BearerTokenMiddleware.LoadTokens(configuration));
        }

        CallerRateLimiter.AddServices(builder.Services);
        // AddAuthorizationFilters applies [Authorize(Roles = ...)] on a tool or prompt: a caller without the role doesn't
        // see it in tools/list or prompts/list, and calling it anyway is refused.
        builder.Services.AddAuthorization();
        // CallCorrelationFilter records which host sent each tool call, and the model's ID for it (Audit/CallCorrelation.cs).
        builder.Services.AddMcpServer()
            .WithHttpTransport(http => http.Stateless = true)
            .AddAuthorizationFilters()
            .WithRequestFilters(filters => filters.AddCallToolFilter(CallCorrelationFilter.Create))
            .WithToolsFromAssembly()
            .WithPromptsFromAssembly();

        var application = builder.Build();
        application.Logger.LogInformation("Authentication mode: {Mode}", useEntra ? "Entra" : "StaticTokens");
        if (envFilePath is not null)
        {
            application.Logger.LogInformation("Using settings from {Path}", envFilePath);
        }

        // Anonymous, so a hosting platform can check the server is up. It doesn't touch the database.
        // Not rate limited: every anonymous caller shares one bucket, so anyone could use it up and make the
        // platform's own probes fail.
        application.MapGet("/health", () => Results.Ok(new { status = "ok" })).DisableRateLimiting();

        // First, so it sees the final status code of every request that the origin check, authentication or the
        // rate limiter rejects.
        // Host filtering rejects a wrong Host header before this runs; the framework logs those (see appsettings.json).
        application.UseMiddleware<RejectedRequestLogger>();

        // Before authentication: a request from a web page on another site is refused, whatever token it carries.
        application.UseMiddleware<OriginCheckMiddleware>();

        if (useEntra)
        {
            application.UseAuthentication();
            application.UseAuthorization();
        }
        else
        {
            application.UseMiddleware<BearerTokenMiddleware>();
        }

        // After authentication: a signed-in caller without exactly one role gets no further.
        application.UseMiddleware<RoleCheckMiddleware>();

        // After authentication, so each caller gets their own limit.
        application.UseRateLimiter();

        // Only the 2026-07-28 protocol, so every call names its host. After the rate limiter, so a host stuck on an
        // older revision can't retry without limit.
        application.UseMiddleware<ProtocolVersionMiddleware>();

        var mcp = application.MapMcp("/mcp");
        if (useEntra)
        {
            mcp.RequireAuthorization(EntraAuthExtensions.ReadPolicy);
        }

        return application;
    }

    // Local walkthrough only: settings that aren't configured come from the Docker setup's .env file.
    // Anything set in user-secrets or the environment always wins.
    private static string? UseEnvFileInDevelopment(WebApplicationBuilder builder)
    {
        if (!builder.Environment.IsDevelopment())
        {
            return null;
        }

        var values = EnvFile.TryRead(builder.Environment.ContentRootPath, out var path);
        if (values is null)
        {
            return null;
        }

        var configuration = builder.Configuration;
        var used = false;
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Trading"))
            && values.GetValueOrDefault("MCP_READER_PASSWORD") is { Length: > 0 } password)
        {
            configuration["ConnectionStrings:Trading"] = EnvFile.BuildReaderConnectionString(password);
            used = true;
        }

        if (!configuration.GetSection("Mcp:Tokens").GetChildren().Any()
            && values.GetValueOrDefault("MCP_TOKEN") is { Length: > 0 } token)
        {
            // The quick start's token sees every tool and every client.
            configuration["Mcp:Tokens:local:Token"] = token;
            configuration["Mcp:Tokens:local:Role"] = CallerRoles.Compliance;
            used = true;
        }

        if (string.IsNullOrWhiteSpace(configuration[OtlpEndpointSetting])
            && values.GetValueOrDefault(OtlpEndpointSetting) is { Length: > 0 } otlpEndpoint)
        {
            configuration[OtlpEndpointSetting] = otlpEndpoint;
            used = true;
        }

        return used ? path : null;
    }

    // Sends every log line, with its fields (caller, host, tool call ID, request ID...), to an OpenTelemetry collector,
    // which any SIEM can read. Off unless OTEL_EXPORTER_OTLP_ENDPOINT, OpenTelemetry's standard setting, is set. The
    // quick start's .env points it at the optional Grafana container (docker compose --profile observability up -d);
    // if that isn't running, the lines are simply dropped.
    private static void ExportLogsWithOpenTelemetry(WebApplicationBuilder builder)
    {
        var endpoint = builder.Configuration[OtlpEndpointSetting];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return;
        }

        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) || endpointUri.Scheme is not ("http" or "https"))
        {
            throw new ServerConfigurationException(
                $"{OtlpEndpointSetting} '{endpoint}' isn't a URL. Use the collector's OTLP address, e.g. http://localhost:4317, or leave it empty.");
        }

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("trading-mcp"))
            .WithLogging(
                logging => logging.AddOtlpExporter(otlp => otlp.Endpoint = endpointUri),
                options =>
                {
                    options.IncludeScopes = true;
                    options.IncludeFormattedMessage = true;
                });
    }

    private static string RequireConnectionString(IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Trading");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ServerConfigurationException($"ConnectionStrings:Trading isn't set. {UserSecretsHint}");
        }

        return connectionString;
    }

    private static bool UsesEntraAuthentication(IConfiguration configuration)
    {
        var authMode = configuration["Auth:Mode"] ?? "StaticTokens";
        if (authMode.Equals("Entra", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (authMode.Equals("StaticTokens", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new ServerConfigurationException($"Unknown Auth:Mode '{authMode}'. Use 'StaticTokens' or 'Entra'.");
    }
}
