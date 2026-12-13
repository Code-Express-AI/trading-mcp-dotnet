using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TradingMcp.Audit;

/// <summary>
/// Runs around every tools/call. It reads the host and the model's tool call ID from the request's _meta, keeps them
/// for the audit service, and adds them, with the request ID, to every log line written during the call.
/// </summary>
internal static class CallCorrelationFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Create(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, ct) =>
        {
            var correlation = CallCorrelation.FromMeta(context.Params?.Meta, CallCorrelation.CurrentRequestId());
            if (context.Services?.GetService<IHttpContextAccessor>()?.HttpContext is { } http)
            {
                correlation.Store(http);
            }

            var log = context.Services?.GetService<ILoggerFactory>()?.CreateLogger(typeof(CallCorrelationFilter));
            using (log?.BeginScope(correlation.ToLogScope()))
            {
                return await next(context, ct);
            }
        };
}
