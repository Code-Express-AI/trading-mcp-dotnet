namespace TradingMcp.Auth;

/// <summary>
/// Logs every request that the origin check, authentication, authorization or the rate limiter turned away, so repeated token
/// guessing or flooding leaves a trace. It also logs 400s, which the MCP transport returns for malformed requests,
/// so a host that sends broken requests can be diagnosed. These go to the app logs, not trading.AuditLog: anyone on the internet
/// can send a request with a bad token, and an append-only table must not fill up with their junk.
/// The supplied token is never logged. The method, path and caller come from the request, so line breaks are taken
/// out: otherwise a path such as /mcp%0A... could add a fake line to the log (log forging).
/// </summary>
internal sealed class RejectedRequestLogger(RequestDelegate next, ILogger<RejectedRequestLogger> log)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);

        if (context.Response.StatusCode is not (StatusCodes.Status400BadRequest
            or StatusCodes.Status401Unauthorized
            or StatusCodes.Status403Forbidden
            or StatusCodes.Status429TooManyRequests))
        {
            return;
        }

        log.LogWarning(
            "Rejected {Method} {Path} with {StatusCode} for caller {Caller} from {RemoteIp} (Authorization header sent: {HasAuthorizationHeader})",
            OneLine(context.Request.Method),
            OneLine(context.Request.Path.Value),
            context.Response.StatusCode,
            OneLine(context.User.GetCallerId()),
            context.Connection.RemoteIpAddress,
            context.Request.Headers.Authorization.Count > 0);
    }

    private static string OneLine(string? text) => (text ?? "").Replace("\r", "").Replace("\n", "");
}
