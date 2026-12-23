using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TradingMcp;
using TradingMcp.Audit;
using TradingMcp.Auth;
using TradingMcp.Repository;

namespace XTests.McpServer;

public class When_Mcp_Server_Application_Is_Built
{
    private const string ConnectionString = "--ConnectionStrings:Trading=Server=localhost;Database=TradingDemo;";
    private const string Token = "--Mcp:Tokens:inspector:Token=test-token-with-more-than-thirty-two-characters";
    private const string Role = "--Mcp:Tokens:inspector:Role=Trader";

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void it_should_explain_a_missing_connection_string(string connectionString)
    {
        var exception = Assert.Throws<ServerConfigurationException>(() =>
            McpServerApplication.Build([$"--ConnectionStrings:Trading={connectionString}", Token, Role]));

        Assert.Equal(
            "ConnectionStrings:Trading isn't set. From the repository root, run: dotnet user-secrets set \"ConnectionStrings:Trading\" \"<connection string>\" --project McpServer",
            exception.Message);
    }

    [Fact]
    public async Task it_should_build_the_connection_string_from_the_env_file_in_development()
    {
        using var directory = new XTests.DataGenerator.TempDirectory();
        directory.WriteEnvFile("MCP_READER_PASSWORD=Reader-From-Env-123");

        await using var application = McpServerApplication.Build(
            ["--environment=Development", $"--contentRoot={directory.Path}", Token, Role]);
        var connection = new SqlConnectionStringBuilder(application.Configuration.GetConnectionString("Trading"));

        Assert.Equal("localhost,1433", connection.DataSource);
        Assert.Equal("TradingDemo", connection.InitialCatalog);
        Assert.Equal("mcp_reader", connection.UserID);
        Assert.Equal("Reader-From-Env-123", connection.Password);
    }

    [Fact]
    public async Task it_should_prefer_a_configured_connection_string_over_the_env_file()
    {
        using var directory = new XTests.DataGenerator.TempDirectory();
        directory.WriteEnvFile("MCP_READER_PASSWORD=Reader-From-Env-123");

        await using var application = McpServerApplication.Build(
            ["--environment=Development", $"--contentRoot={directory.Path}", ConnectionString, Token, Role]);

        Assert.Equal("Server=localhost;Database=TradingDemo;", application.Configuration.GetConnectionString("Trading"));
    }

    [Fact]
    public async Task it_should_take_the_bearer_token_from_the_env_file_in_development()
    {
        using var directory = new XTests.DataGenerator.TempDirectory();
        directory.WriteEnvFile("MCP_READER_PASSWORD=Reader-From-Env-123\nMCP_TOKEN=token-from-env-file-with-more-than-32-characters");

        await using var application = McpServerApplication.Build(["--environment=Development", $"--contentRoot={directory.Path}"]);

        var token = Assert.Single(application.Services.GetRequiredService<BearerToken[]>());
        Assert.Equal(("local", "Compliance"), (token.Name, token.Role));
    }

    [Fact]
    public async Task it_should_prefer_configured_tokens_over_the_env_file()
    {
        using var directory = new XTests.DataGenerator.TempDirectory();
        directory.WriteEnvFile("MCP_READER_PASSWORD=Reader-From-Env-123\nMCP_TOKEN=token-from-env-file-with-more-than-32-characters");

        await using var application = McpServerApplication.Build(["--environment=Development", $"--contentRoot={directory.Path}", Token, Role]);

        Assert.Equal("inspector", Assert.Single(application.Services.GetRequiredService<BearerToken[]>()).Name);
    }

    [Fact]
    public void it_should_never_read_the_env_file_in_production()
    {
        using var directory = new XTests.DataGenerator.TempDirectory();
        directory.WriteEnvFile("MCP_READER_PASSWORD=Reader-From-Env-123");

        var exception = Assert.Throws<ServerConfigurationException>(() =>
            McpServerApplication.Build(["--environment=Production", $"--contentRoot={directory.Path}", Token, Role]));

        Assert.StartsWith("ConnectionStrings:Trading isn't set.", exception.Message);
    }

    [Fact]
    public void it_should_reject_an_unknown_authentication_mode()
    {
        var exception = Assert.Throws<ServerConfigurationException>(() =>
            McpServerApplication.Build([ConnectionString, Token, Role, "--Auth:Mode=Unknown"]));

        Assert.Equal("Unknown Auth:Mode 'Unknown'. Use 'StaticTokens' or 'Entra'.", exception.Message);
    }

    [Fact]
    public void it_should_explain_a_log_endpoint_that_is_not_a_url()
    {
        var exception = Assert.Throws<ServerConfigurationException>(() =>
            McpServerApplication.Build([ConnectionString, Token, Role, "--OTEL_EXPORTER_OTLP_ENDPOINT=localhost:4317"]));

        Assert.StartsWith("OTEL_EXPORTER_OTLP_ENDPOINT 'localhost:4317' isn't a URL.", exception.Message);
    }

    [Fact]
    public void it_should_fail_while_building_when_no_bearer_tokens_are_configured()
    {
        var exception = Assert.Throws<ServerConfigurationException>(() => McpServerApplication.Build([ConnectionString]));

        Assert.StartsWith("No bearer tokens are set.", exception.Message);
    }

    [Fact]
    public async Task it_should_build_the_static_token_application_with_its_services()
    {
        await using var application = McpServerApplication.Build([ConnectionString, Token, Role]);

        Assert.NotNull(application.Services.GetRequiredService<ITradingRepository>());
        Assert.NotNull(application.Services.GetRequiredService<IAuditService>());
        Assert.Single(application.Services.GetRequiredService<BearerToken[]>());
        Assert.NotNull(application.Services.GetRequiredService<IOptions<RateLimiterOptions>>().Value.GlobalLimiter);
    }

    [Fact]
    public async Task it_should_limit_request_bodies_to_64_kilobytes()
    {
        await using var application = McpServerApplication.Build([ConnectionString, Token, Role]);

        var kestrel = application.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;

        Assert.Equal(64 * 1024, kestrel.Limits.MaxRequestBodySize);
    }

    [Fact]
    public async Task it_should_register_entra_authentication_and_protect_the_mcp_endpoint_without_needing_tokens()
    {
        await using var application = McpServerApplication.Build(
            [ConnectionString, "--Auth:Mode=Entra", "--Entra:TenantId=test-tenant", "--Entra:ClientId=test-client"]);
        var schemeProvider = application.Services.GetRequiredService<IAuthenticationSchemeProvider>();
        var policyProvider = application.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        Assert.NotNull(await schemeProvider.GetDefaultAuthenticateSchemeAsync());
        Assert.NotNull(await policyProvider.GetPolicyAsync(EntraAuthExtensions.ReadPolicy));
    }
}
