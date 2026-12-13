using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using TradingMcp.Auth;

namespace XTests.McpServer;

public class When_Protocol_Version_Is_Checked
{
    private int _nextCallCount;

    private ProtocolVersionMiddleware CreateMiddleware() =>
        new(_ => { _nextCallCount++; return Task.CompletedTask; }, NullLogger<ProtocolVersionMiddleware>.Instance);

    private static DefaultHttpContext CreateRequest(string path, string? version)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        if (version is not null)
        {
            context.Request.Headers["MCP-Protocol-Version"] = version;
        }

        return context;
    }

    [Fact]
    public async Task it_should_let_a_2026_07_28_request_through()
    {
        await CreateMiddleware().InvokeAsync(CreateRequest("/mcp", "2026-07-28"));

        Assert.Equal(1, _nextCallCount);
    }

    // No header at all is what an older host's initialize sends.
    [Theory]
    [InlineData("2025-11-25")]
    [InlineData("2025-06-18")]
    [InlineData(null)]
    public async Task it_should_refuse_any_other_version_and_say_how_to_fix_it(string? version)
    {
        var context = CreateRequest("/mcp", version);

        await CreateMiddleware().InvokeAsync(context);

        Assert.Equal(0, _nextCallCount);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var error = JsonDocument.Parse(context.Response.Body).RootElement.GetProperty("error");
        Assert.Equal(ProtocolVersionMiddleware.RefusalMessage, error.GetProperty("message").GetString());
        Assert.Equal("2026-07-28", error.GetProperty("data").GetProperty("supported")[0].GetString());
    }

    [Fact]
    public async Task it_should_leave_the_health_check_alone()
    {
        await CreateMiddleware().InvokeAsync(CreateRequest("/health", version: null));

        Assert.Equal(1, _nextCallCount);
    }
}
