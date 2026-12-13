using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace TradingMcp.Auth;

internal sealed record BearerToken(string Name, string Role, byte[] Hash);

/// <summary>
/// Minimal bearer-token authentication. Each client gets its own named token, with one role
/// (Mcp:Tokens:copilot:Token and Mcp:Tokens:copilot:Role, ...), so the audit log shows WHICH client made each call and
/// one token can be revoked without touching the others. The name is also the caller's key for row-level security,
/// and the role (Trader or Compliance) decides which tools the caller gets.
///
/// This is the simple version, used while building the server. For production, validate JWTs from Microsoft Entra ID
/// with AddJwtBearer instead - you get expiry, rotation and per-user identity.
/// </summary>
internal sealed class BearerTokenMiddleware(RequestDelegate next, BearerToken[] tokens)
{
    private const int MinTokenLength = 32;

    private const string SetTokenHint =
        "From the repository root, run: dotnet user-secrets set \"Mcp:Tokens:<name>:Token\" \"<random token of 32+ characters>\" --project McpServer, " +
        "then: dotnet user-secrets set \"Mcp:Tokens:<name>:Role\" \"Trader\" --project McpServer";

    // Called while the app is built, so a missing or weak token, or a missing or unknown role, stops the server
    // before it starts. Only hashes are kept in memory; comparison is on equal-length digests.
    public static BearerToken[] LoadTokens(IConfiguration configuration)
    {
        var configured = configuration.GetSection("Mcp:Tokens").GetChildren().ToList();
        if (configured.Count == 0)
        {
            throw new ServerConfigurationException($"No bearer tokens are set. {SetTokenHint}");
        }

        return configured.Select(LoadToken).ToArray();
    }

    private static BearerToken LoadToken(IConfigurationSection section)
    {
        // The v1 form, Mcp:Tokens:<name> set to the token itself, has no role.
        if (section.Value is not null)
        {
            throw new ServerConfigurationException(
                $"Mcp:Tokens:{section.Key} needs a role now: set the token as Mcp:Tokens:{section.Key}:Token and the role as " +
                $"Mcp:Tokens:{section.Key}:Role, then remove Mcp:Tokens:{section.Key}. {SetTokenHint}");
        }

        var token = section["Token"];
        if (string.IsNullOrEmpty(token) || token.Length < MinTokenLength)
        {
            throw new ServerConfigurationException(
                $"Mcp:Tokens:{section.Key}:Token must be at least {MinTokenLength} characters. {SetTokenHint}");
        }

        var role = section["Role"];
        if (!CallerRoles.All.Contains(role))
        {
            throw new ServerConfigurationException(
                $"Mcp:Tokens:{section.Key}:Role must be {CallerRoles.Trader} or {CallerRoles.Compliance}, not '{role}'. {SetTokenHint}");
        }

        return new BearerToken(section.Key, role!, Hash(token));
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Anonymous health probe for the hosting platform. Exposes nothing.
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await next(context);
            return;
        }

        var header = context.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var supplied = Hash(header[7..].Trim());
            foreach (var (name, role, hash) in tokens)
            {
                if (CryptographicOperations.FixedTimeEquals(supplied, hash))
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.Name, name), new Claim(ClaimTypes.Role, role)], authenticationType: "Bearer"));
                    await next(context);
                    return;
                }
            }
        }

        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = "Bearer";
    }

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
}
