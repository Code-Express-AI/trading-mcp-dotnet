using System.Text.Json.Nodes;
using TradingMcp.Audit;

namespace XTests.McpServer;

// The _meta of real tools/call requests, captured on 13 Dec 2026 (clientCapabilities left out).
public class When_Call_Correlation_Is_Read
{
    private static JsonObject Meta(string json) => JsonNode.Parse(json)!.AsObject();

    [Fact]
    public void it_should_read_the_host_and_tool_call_id_claude_code_sends()
    {
        var correlation = CallCorrelation.FromMeta(Meta("""
            {
              "io.modelcontextprotocol/protocolVersion": "2026-07-28",
              "io.modelcontextprotocol/clientInfo": { "name": "claude-code", "title": "Claude Code", "version": "2.1.346" },
              "claudecode/toolUseId": "toolu_01VtWbxca83wEnUZLrQXn1nL",
              "progressToken": 1
            }
            """), "4bf92f3577b34da6a3ce929d0e0e4736");

        Assert.Equal(new CallCorrelation("claude-code 2.1.346", "toolu_01VtWbxca83wEnUZLrQXn1nL", "4bf92f3577b34da6a3ce929d0e0e4736"), correlation);
    }

    [Fact]
    public void it_should_read_the_host_and_tool_call_id_copilot_sends()
    {
        var correlation = CallCorrelation.FromMeta(Meta("""
            {
              "com.github.copilot/toolCallId": "call_055a68c13b074b3f9011bcb48d147216",
              "io.modelcontextprotocol/protocolVersion": "2026-07-28",
              "io.modelcontextprotocol/clientInfo": { "name": "vscode-agent-host", "version": "1.150.0" },
              "progressToken": 9
            }
            """), null);

        Assert.Equal("vscode-agent-host 1.150.0", correlation.Host);
        Assert.Equal("call_055a68c13b074b3f9011bcb48d147216", correlation.ToolCallId);
    }

    [Fact]
    public void it_should_record_nothing_a_host_does_not_send()
    {
        var correlation = CallCorrelation.FromMeta(Meta("""{ "io.modelcontextprotocol/clientInfo": { "name": "inspector-cli" } }"""), null);

        Assert.Equal("inspector-cli", correlation.Host);
        Assert.Null(correlation.ToolCallId);
        Assert.Equal(CallCorrelation.None, CallCorrelation.FromMeta(null, null));
    }

    [Fact]
    public void it_should_keep_host_values_short_and_on_one_line()
    {
        var correlation = CallCorrelation.FromMeta(new JsonObject
        {
            ["io.modelcontextprotocol/clientInfo"] = new JsonObject { ["name"] = "fake\r\nhost", ["version"] = new string('9', 500) },
            ["claudecode/toolUseId"] = new JsonObject { ["not"] = "a string" },
            ["com.github.copilot/toolCallId"] = "call_" + new string('x', 500)
        }, null);

        Assert.Equal(CallCorrelation.MaxHostLength, correlation.Host!.Length);
        Assert.StartsWith("fakehost 999", correlation.Host);
        Assert.Equal(CallCorrelation.MaxToolCallIdLength, correlation.ToolCallId!.Length);
    }
}
