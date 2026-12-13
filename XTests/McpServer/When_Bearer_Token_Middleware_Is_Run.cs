using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using TradingMcp;
using TradingMcp.Auth;

namespace XTests.McpServer;

public class When_Bearer_Token_Middleware_Is_Run
{
    private const string ConfiguredToken = "test-token-with-more-than-thirty-two-characters";

    private int _nextCallCount;

    private static IConfiguration CreateConfiguration(params (string Name, string? Token, string? Role)[] tokens) =>
        CreateRawConfiguration(tokens.SelectMany(token => new[]
        {
            new KeyValuePair<string, string?>($"Mcp:Tokens:{token.Name}:Token", token.Token),
            new KeyValuePair<string, string?>($"Mcp:Tokens:{token.Name}:Role", token.Role)
        }));

    private static IConfiguration CreateRawConfiguration(IEnumerable<KeyValuePair<string, string?>> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

    private BearerTokenMiddleware CreateMiddleware() =>
        new(_ => { _nextCallCount++; return Task.CompletedTask; },
            BearerTokenMiddleware.LoadTokens(CreateConfiguration(("inspector", ConfiguredToken, "Trader"))));

    private static DefaultHttpContext CreateRequest(string path, string? authorization = null)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Headers.Authorization = authorization;
        return context;
    }

    [Fact]
    public async Task it_should_allow_health_requests_without_a_token()
    {
        var context = CreateRequest("/health/ready");

        await CreateMiddleware().InvokeAsync(context);

        Assert.Equal(1, _nextCallCount);
        Assert.NotEqual(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Basic abc")]
    [InlineData("Bearer wrong-token")]
    public async Task it_should_reject_missing_or_invalid_authorization_headers(string authorization)
    {
        var context = CreateRequest("/mcp", authorization);

        await CreateMiddleware().InvokeAsync(context);

        Assert.Equal(0, _nextCallCount);
        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal("Bearer", context.Response.Headers.WWWAuthenticate);
    }

    [Fact]
    public async Task it_should_authenticate_the_matching_named_token()
    {
        var context = CreateRequest("/mcp", $"bEaReR  {ConfiguredToken} ");

        await CreateMiddleware().InvokeAsync(context);

        Assert.Equal(1, _nextCallCount);
        Assert.True(context.User.Identity?.IsAuthenticated);
        Assert.Equal("inspector", context.User.Identity?.Name);
        Assert.Equal("Trader", context.User.GetRole());
    }

    [Fact]
    public void it_should_explain_how_to_set_a_token_when_none_are_configured()
    {
        var exception = Assert.Throws<ServerConfigurationException>(() => BearerTokenMiddleware.LoadTokens(CreateRawConfiguration([])));

        Assert.StartsWith("No bearer tokens are set.", exception.Message);
        Assert.Contains("dotnet user-secrets set \"Mcp:Tokens:<name>:Token\"", exception.Message);
        Assert.Contains("dotnet user-secrets set \"Mcp:Tokens:<name>:Role\" \"Trader\"", exception.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short-token")]
    public void it_should_name_the_token_that_is_empty_or_too_short(string value)
    {
        var exception = Assert.Throws<ServerConfigurationException>(() =>
            BearerTokenMiddleware.LoadTokens(CreateConfiguration(("inspector", ConfiguredToken, "Trader"), ("desktop", value, "Trader"))));

        Assert.StartsWith("Mcp:Tokens:desktop:Token must be at least 32 characters.", exception.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Admin")]
    [InlineData("Trader,Compliance")]
    [InlineData("trader")]
    public void it_should_name_the_token_whose_role_is_missing_or_unknown(string? role)
    {
        var exception = Assert.Throws<ServerConfigurationException>(() =>
            BearerTokenMiddleware.LoadTokens(CreateConfiguration(("desktop", ConfiguredToken, role))));

        Assert.StartsWith($"Mcp:Tokens:desktop:Role must be Trader or Compliance, not '{role}'.", exception.Message);
    }

    // v1 set Mcp:Tokens:<name> to the token itself, with no role.
    [Fact]
    public void it_should_explain_how_to_move_a_v1_token_to_the_form_with_a_role()
    {
        var exception = Assert.Throws<ServerConfigurationException>(() =>
            BearerTokenMiddleware.LoadTokens(CreateRawConfiguration([new("Mcp:Tokens:copilot", ConfiguredToken)])));

        Assert.StartsWith(
            "Mcp:Tokens:copilot needs a role now: set the token as Mcp:Tokens:copilot:Token and the role as Mcp:Tokens:copilot:Role, then remove Mcp:Tokens:copilot.",
            exception.Message);
    }
}
