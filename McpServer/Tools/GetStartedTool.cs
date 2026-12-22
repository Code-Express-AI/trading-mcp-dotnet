using System.ComponentModel;
using ModelContextProtocol.Server;
using TradingMcp.Audit;
using TradingMcp.Auth;
using TradingMcp.Model;
using TradingMcp.Prompts;

namespace TradingMcp.Tools;

/// <summary>
/// For the user who asks the model "what can this server do?". MCP prompts are invisible to the model (only the host
/// lists them), so this tool tells the model which ones the caller may run and how. It doesn't touch the database.
/// </summary>
[McpServerToolType]
public sealed class GetStartedTool(IAuditService audit, IHttpContextAccessor http)
{
    internal const string HowToRun =
        "Type / in the chat and pick this prompt from the list, e.g. /mcp.trading.{0} in VS Code or " +
        "/mcp__trading__{0} in Claude Code (the middle part is the name the server was added under).";

    [McpServerTool(Name = "get_started", ReadOnly = true)]
    [Description("Lists the ready-made prompts (recipes) this server offers the user, with an example of each and how to run one. " +
                 "Call this when the user asks for help with this server, what it can do, or how to use it. " +
                 "Tell the user they can run a prompt themselves by typing / in the chat, or just ask questions in plain English.")]
    public Task<IReadOnlyList<PromptRecipe>> GetStarted(CancellationToken ct = default) =>
        audit.RunAsync<PromptRecipe>("get_started", new { }, () =>
        {
            var isCompliance = http.HttpContext?.User.GetRole() == CallerRoles.Compliance;
            IReadOnlyList<PromptRecipe> recipes =
            [
                .. TradingPrompts.All
                    .Where(prompt => isCompliance || !prompt.ComplianceOnly)
                    .Select(prompt => new PromptRecipe(prompt.Name, prompt.Description, prompt.Example, string.Format(HowToRun, prompt.Name)))
            ];
            return Task.FromResult(recipes);
        });
}
