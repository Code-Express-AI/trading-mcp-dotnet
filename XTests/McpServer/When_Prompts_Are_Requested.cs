using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TradingMcp.Audit;
using TradingMcp.Auth;
using TradingMcp.Prompts;
using TradingMcp.Tools;

namespace XTests.McpServer;

public class When_Prompts_Are_Requested
{
    [Fact]
    public void it_should_put_the_client_name_into_the_recipe()
    {
        var text = TradingPrompts.GetClientReview(" Thompson ");

        Assert.Contains("Call find_accounts with name \"Thompson\".", text);
        Assert.Contains("get_portfolio_summary", text);
    }

    [Theory]
    [InlineData("a", "clientName must be at least 2 characters, for example 'Thompson'.")]
    [InlineData(null, "clientName must be at least 2 characters, for example 'Thompson'.")]
    [InlineData("%%", "clientName may only contain letters, digits, spaces, apostrophes ('), hyphens and full stops.")]
    public void it_should_refuse_a_client_name_find_accounts_would_refuse(string? clientName, string expectedMessage)
    {
        Assert.Equal(expectedMessage, Assert.Throws<ToolArgumentException>(() => TradingPrompts.GetClientReview(clientName!)).Message);
        Assert.Equal(expectedMessage, Assert.Throws<ToolArgumentException>(() => TradingPrompts.GetKycReview(clientName!)).Message);
    }

    [Fact]
    public void it_should_refuse_a_client_name_over_100_characters()
    {
        var exception = Assert.Throws<ToolArgumentException>(() => TradingPrompts.GetClientReview(new string('x', 101)));

        Assert.Equal("clientName must be at most 100 characters.", exception.Message);
    }

    [Theory]
    [InlineData(CallerRoles.Trader, new[] { "client_review", "market_overview" })]
    [InlineData(CallerRoles.Compliance, new[] { "client_review", "market_overview", "kyc_review" })]
    public async Task it_should_list_only_the_prompts_the_callers_role_may_run(string role, string[] expected)
    {
        var tool = new GetStartedTool(new PassThroughAuditService(), CallerWithRole(role));

        var recipes = await tool.GetStarted();

        Assert.Equal(expected, recipes.Select(recipe => recipe.Prompt));
        Assert.Contains("/mcp__trading__client_review", recipes[0].HowToRun);
    }

    private static HttpContextAccessor CallerWithRole(string role) => new()
    {
        HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test"))
        }
    };

    private sealed class PassThroughAuditService : IAuditService
    {
        public Task<IReadOnlyList<T>> RunAsync<T>(string tool, object args, Func<Task<IReadOnlyList<T>>> action) => action();
    }
}
