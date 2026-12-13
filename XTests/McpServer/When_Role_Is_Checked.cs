using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using TradingMcp.Auth;

namespace XTests.McpServer;

public class When_Role_Is_Checked
{
    private int _nextCallCount;

    private static DefaultHttpContext RequestFrom(params string[] roles)
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("preferred_username", "alice@example.com"), .. roles.Select(role => new Claim("roles", role))],
            authenticationType: "Test", nameType: "preferred_username", roleType: "roles"));
        return context;
    }

    private async Task<string> RunAsync(HttpContext context)
    {
        await new RoleCheckMiddleware(_ => { _nextCallCount++; return Task.CompletedTask; }, NullLogger<RoleCheckMiddleware>.Instance)
            .InvokeAsync(context);
        context.Response.Body.Position = 0;
        return await new StreamReader(context.Response.Body).ReadToEndAsync();
    }

    [Theory]
    [InlineData("Trader")]
    [InlineData("Compliance")]
    public async Task it_should_let_a_caller_with_exactly_one_role_through(string role)
    {
        await RunAsync(RequestFrom(role, "Some.Other.Role"));

        Assert.Equal(1, _nextCallCount);
    }

    // Privilege creep: someone kept an old role when they got a new one.
    [Fact]
    public async Task it_should_refuse_a_caller_with_both_roles_and_say_why()
    {
        var context = RequestFrom("Trader", "Compliance");

        var body = await RunAsync(context);

        Assert.Equal(0, _nextCallCount);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("Your account has more than one role (Trader, Compliance). Ask your administrator to assign one.", body);
    }

    [Fact]
    public async Task it_should_refuse_a_caller_with_no_role_rather_than_treat_them_as_a_trader()
    {
        var context = RequestFrom("Mcp.Read.All");

        var body = await RunAsync(context);

        Assert.Equal(0, _nextCallCount);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("Your account has no role. Ask your administrator to assign one: Trader or Compliance.", body);
    }

    // Authentication answers those with 401; this check is only for callers who got in.
    [Fact]
    public async Task it_should_leave_an_anonymous_request_to_authentication()
    {
        await RunAsync(new DefaultHttpContext());

        Assert.Equal(1, _nextCallCount);
    }
}
