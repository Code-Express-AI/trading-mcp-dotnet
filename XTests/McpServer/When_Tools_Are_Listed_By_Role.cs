using System.Net;
using System.Net.Http.Headers;
using System.Text;
using TradingMcp;

namespace XTests.McpServer;

// Runs the real pipeline on a random port, with a trader token and a compliance token. Only a real request proves the
// SDK's authorization filter is wired up: a trader must not even see the KYC tool, and calling it anyway is refused.
// Neither request reaches the database.
public class When_Tools_Are_Listed_By_Role : IAsyncLifetime
{
    private const string TraderToken = "trader-token-with-more-than-thirty-two-characters";
    private const string ComplianceToken = "compliance-token-with-more-than-thirty-two-characters";

    private readonly Microsoft.AspNetCore.Builder.WebApplication _application = McpServerApplication.Build(
    [
        "--environment=Production", $"--contentRoot={AppContext.BaseDirectory}", "--urls=http://127.0.0.1:0",
        "--ConnectionStrings:Trading=Server=localhost;Database=TradingDemo;",
        $"--Mcp:Tokens:copilot:Token={TraderToken}", "--Mcp:Tokens:copilot:Role=Trader",
        $"--Mcp:Tokens:compliance:Token={ComplianceToken}", "--Mcp:Tokens:compliance:Role=Compliance"
    ]);

    public async ValueTask InitializeAsync() => await _application.StartAsync();

    public async ValueTask DisposeAsync()
    {
        await _application.StopAsync();
        await _application.DisposeAsync();
    }

    // A request as a 2026-07-28 host sends it: the version, method and tool name in headers, and the host and its
    // capabilities in every request's _meta. The SDK refuses a request without them.
    private async Task<(HttpStatusCode Status, string Body)> SendAsync(
        string token, string method, string parameters, string protocolVersion = "2026-07-28", string? toolName = null)
    {
        const string meta = """
            "_meta":{"io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientInfo":{"name":"xunit","version":"1"},"io.modelcontextprotocol/clientCapabilities":{}}
            """;
        var body = $$"""{"jsonrpc":"2.0","id":1,"method":"{{method}}","params":{{parameters.Insert(1, parameters == "{}" ? meta : meta + ",")}}}""";
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_application.Urls.First()}/mcp")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        request.Headers.Add("MCP-Protocol-Version", protocolVersion);
        request.Headers.Add("Mcp-Method", method);
        if (toolName is not null)
        {
            request.Headers.Add("Mcp-Name", toolName);
        }

        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task it_should_refuse_a_host_on_an_older_protocol()
    {
        var (status, body) = await SendAsync(ComplianceToken, "tools/list", "{}", protocolVersion: "2025-11-25");

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("This server needs MCP protocol 2026-07-28.", body);
    }

    [Fact]
    public async Task it_should_list_the_kyc_tool_for_compliance_only()
    {
        var trader = await SendAsync(TraderToken, "tools/list", "{}");
        var compliance = await SendAsync(ComplianceToken, "tools/list", "{}");

        Assert.Contains("\"find_accounts\"", trader.Body);
        Assert.DoesNotContain("search_kyc_notes", trader.Body);
        Assert.Contains("\"search_kyc_notes\"", compliance.Body);
    }

    [Fact]
    public async Task it_should_refuse_a_trader_who_calls_the_kyc_tool_anyway()
    {
        var (_, body) = await SendAsync(TraderToken, "tools/call", """{"name":"search_kyc_notes","arguments":{"question":"source of funds"}}""",
            toolName: "search_kyc_notes");

        Assert.Contains("Access forbidden: This tool requires authorization.", body);
        Assert.DoesNotContain("\"result\"", body);
    }

    [Fact]
    public async Task it_should_list_the_kyc_prompt_for_compliance_only()
    {
        var trader = await SendAsync(TraderToken, "prompts/list", "{}");
        var compliance = await SendAsync(ComplianceToken, "prompts/list", "{}");

        Assert.Contains("\"client_review\"", trader.Body);
        Assert.Contains("\"market_overview\"", trader.Body);
        Assert.DoesNotContain("kyc_review", trader.Body);
        Assert.Contains("\"kyc_review\"", compliance.Body);
    }

    [Fact]
    public async Task it_should_refuse_a_trader_who_asks_for_the_kyc_prompt_anyway()
    {
        var (_, body) = await SendAsync(TraderToken, "prompts/get", """{"name":"kyc_review","arguments":{"clientName":"Thompson"}}""",
            toolName: "kyc_review");

        Assert.Contains("Access forbidden: This prompt requires authorization.", body);
        Assert.DoesNotContain("\"result\"", body);
    }

    [Fact]
    public async Task it_should_give_compliance_the_kyc_recipe()
    {
        var (_, body) = await SendAsync(ComplianceToken, "prompts/get", """{"name":"kyc_review","arguments":{"clientName":"Thompson"}}""",
            toolName: "kyc_review");

        Assert.Contains("search_kyc_notes", body);
    }

    [Fact]
    public async Task it_should_list_get_started_with_a_description_that_answers_a_request_for_help()
    {
        var (_, body) = await SendAsync(TraderToken, "tools/list", "{}");

        Assert.Contains("\"get_started\"", body);
        Assert.Contains("Call this when the user asks for help with this server", body);
    }
}
