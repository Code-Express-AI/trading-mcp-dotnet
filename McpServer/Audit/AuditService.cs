using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol;
using TradingMcp.Auth;
using TradingMcp.Repository;
using TradingMcp.Tools;

namespace TradingMcp.Audit;

/// <summary>
/// Wraps every tool call: who called it, with what arguments, how long it took, how many rows came
/// back, and whether it succeeded. Argument problems go back to the model as they are, so it can fix them,
/// and so does "the database is unavailable, ask again in a minute".
/// Any other error is logged in full on the server, but only a generic message goes back to the model,
/// so schema details never leak into a conversation.
/// The log line and the audit row carry the host, the model's tool call ID and the request ID (CallCorrelation.cs),
/// so both can be matched to a log of the conversation.
/// </summary>
public sealed class AuditService(
    ITradingRepository repo,
    IHttpContextAccessor http,
    IConfiguration config,
    ILogger<AuditService> log) : IAuditService
{
    internal const string GenericErrorMessage =
        "The server couldn't complete this request. It isn't caused by the arguments, so don't retry with different ones.";

    // Banks often require "no audit record, no data". Set Audit:FailClosed=true to refuse
    // to return results when the audit row can't be written.
    private readonly bool _failClosed = config.GetValue("Audit:FailClosed", false);

    public async Task<IReadOnlyList<T>> RunAsync<T>(
        string tool, object args, Func<Task<IReadOnlyList<T>>> action)
    {
        var caller = http.HttpContext?.User.GetCallerId() ?? "anonymous";
        var timer = Stopwatch.StartNew();
        IReadOnlyList<T>? rows = null;
        string? error = null;

        try
        {
            rows = await action();
            return rows;
        }
        catch (ToolArgumentException ex)
        {
            error = Truncate($"Invalid arguments: {ex.Message}", 500);
            throw;
        }
        catch (DatabaseUnavailableException ex)
        {
            error = ex.Message;
            throw;
        }
        catch (OperationCanceledException)
        {
            error = "Cancelled";
            throw;
        }
        catch (Exception ex)
        {
            error = Truncate($"{ex.GetType().Name}: {ex.Message}", 500);
            log.LogError(ex, "Tool {Tool} failed for caller {Caller}", tool, caller);
            throw new McpException(GenericErrorMessage);
        }
        finally
        {
            timer.Stop();
            var correlation = CallCorrelation.Get(http.HttpContext);
            log.LogInformation(
                "Tool {Tool} for caller {Caller} from {Host}: {Outcome} in {DurationMs} ms (tool call {ToolCallId}, request {RequestId})",
                tool, caller, correlation.Host ?? "unknown host", error is null ? $"{rows?.Count} rows" : "failed",
                timer.ElapsedMilliseconds, correlation.ToolCallId ?? "none", correlation.RequestId ?? "none");
            await WriteAuditAsync(caller, tool, args, rows?.Count, (int)timer.ElapsedMilliseconds, error, correlation);
        }
    }

    private async Task WriteAuditAsync(
        string caller, string tool, object args, int? rowCount, int durationMs, string? error, CallCorrelation correlation)
    {
        try
        {
            await repo.WriteAuditAsync(
                caller, tool, Truncate(JsonSerializer.Serialize(args), 4000),
                rowCount, durationMs, success: error is null, error, correlation.Host, correlation.ToolCallId);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "AUDIT WRITE FAILED for tool {Tool}, caller {Caller}", tool, caller);
            if (_failClosed)
                throw new McpException("Audit log unavailable; request refused.");
        }
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
