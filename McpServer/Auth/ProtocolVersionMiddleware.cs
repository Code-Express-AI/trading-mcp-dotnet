using ModelContextProtocol;

namespace TradingMcp.Auth;

/// <summary>
/// Refuses any MCP request that isn't on the 2026-07-28 protocol revision. From that revision on, every request carries
/// the host's name in _meta, so every call that gets through says which host sent it. Older revisions send it once, in
/// initialize, which this stateless server never sees again. The SDK still accepts older revisions, so the check is ours.
/// The answer is the one the revision asks for: 400, with an UnsupportedProtocolVersion error listing what we support.
/// </summary>
internal sealed class ProtocolVersionMiddleware(RequestDelegate next, ILogger<ProtocolVersionMiddleware> log)
{
    // The SDK's own constants for these are internal.
    internal const string SupportedVersion = "2026-07-28";
    private const string ProtocolVersionHeader = "MCP-Protocol-Version";

    internal const string RefusalMessage =
        $"This server needs MCP protocol {SupportedVersion}. In MCP Inspector, set Protocol Era to modern.";

    public async Task InvokeAsync(HttpContext context)
    {
        var requested = context.Request.Headers[ProtocolVersionHeader].ToString();
        if (!context.Request.Path.StartsWithSegments("/mcp") || requested == SupportedVersion)
        {
            await next(context);
            return;
        }

        log.LogInformation("Refused MCP protocol version '{Requested}' from {UserAgent}.",
            requested.Length > 0 ? requested[..Math.Min(requested.Length, 40)] : "(none)",
            context.Request.Headers.UserAgent.ToString() is { Length: > 0 } agent ? agent[..Math.Min(agent.Length, 100)] : "(none)");

        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        await context.Response.WriteAsJsonAsync(new
        {
            jsonrpc = "2.0",
            id = (string?)null,
            error = new
            {
                code = (int)McpErrorCode.UnsupportedProtocolVersion,
                message = RefusalMessage,
                data = new { supported = new[] { SupportedVersion }, requested }
            }
        });
    }
}
