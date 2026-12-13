using System.Diagnostics;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;

namespace TradingMcp.Audit;

/// <summary>
/// What links one tool call to the rest of the story: which host sent it, the model's ID for the tool call, and the
/// ID of this request. Written to every log line for the call and to its audit rows.
/// - Host: from clientInfo, which the 2026-07-28 protocol puts in every request's _meta, for example "claude-code 2.1.346".
/// - ToolCallId: the ID the model gave the tool call, which a gateway in front of the model logs as well. It isn't in
///   the MCP specification, so each host uses its own _meta key.
/// - RequestId: the W3C trace ID ASP.NET Core gives this request. OpenTelemetry puts the same ID on every log line.
/// The host sends the first two, so they're for matching logs, not evidence: the model can't change them, but a host
/// could send anything.
/// </summary>
public sealed record CallCorrelation(string? Host, string? ToolCallId, string? RequestId)
{
    internal const int MaxHostLength = 200;
    internal const int MaxToolCallIdLength = 100;

    // Tested with both hosts: Claude Code sends toolu_..., Copilot in VS Code sends call_...
    private static readonly string[] ToolCallIdKeys = ["claudecode/toolUseId", "com.github.copilot/toolCallId"];

    private static readonly object ItemsKey = new();

    public static CallCorrelation None { get; } = new(null, null, null);

    public static CallCorrelation FromMeta(JsonObject? meta, string? requestId)
    {
        var clientInfo = meta?[MetaKeys.ClientInfo] as JsonObject;
        var host = $"{Text(clientInfo?["name"])} {Text(clientInfo?["version"])}";
        var toolCallId = ToolCallIdKeys.Select(key => Text(meta?[key])).FirstOrDefault(id => id.Length > 0);

        return new CallCorrelation(Clean(host, MaxHostLength), Clean(toolCallId, MaxToolCallIdLength), requestId);
    }

    // The trace ID of the request, or null outside one (tests, startup).
    public static string? CurrentRequestId() =>
        Activity.Current is { } activity ? activity.TraceId.ToHexString() : null;

    public static CallCorrelation Get(HttpContext? context) =>
        context?.Items[ItemsKey] as CallCorrelation ?? None with { RequestId = CurrentRequestId() };

    public void Store(HttpContext context) => context.Items[ItemsKey] = this;

    public Dictionary<string, object?> ToLogScope() => new()
    {
        ["Host"] = Host,
        ["ToolCallId"] = ToolCallId,
        ["RequestId"] = RequestId
    };

    private static string Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : "";

    // The values come from the host, so they go into logs and the audit table only as short, single-line text.
    private static string? Clean(string? value, int maxLength)
    {
        var cleaned = new string((value ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (cleaned.Length == 0)
        {
            return null;
        }

        return cleaned.Length <= maxLength ? cleaned : cleaned[..maxLength];
    }
}
