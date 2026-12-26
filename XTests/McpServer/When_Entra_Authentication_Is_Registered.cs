using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore.Authentication;
using TradingMcp;
using TradingMcp.Auth;

namespace XTests.McpServer;

public class When_Entra_Authentication_Is_Registered
{
    private static IConfiguration CreateConfiguration(string? tenantId = "tenant-id", string? clientId = "client-id", string? applicationIdUri = null) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Entra:TenantId"] = tenantId,
                ["Entra:ClientId"] = clientId,
                ["Entra:ApplicationIdUri"] = applicationIdUri
            })
            .Build();

    private static IAuthorizationService CreateAuthorizationService() =>
        new ServiceCollection().AddLogging().AddEntraAuth(CreateConfiguration()).BuildServiceProvider()
            .GetRequiredService<IAuthorizationService>();

    // As the JWT bearer handler builds it: Entra puts app roles in the "roles" claim (RoleClaimType = "roles").
    private static ClaimsPrincipal CreateAuthenticatedUser(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "Test", nameType: "preferred_username", roleType: "roles"));

    private static async Task<bool> IsAuthorized(ClaimsPrincipal user) =>
        (await CreateAuthorizationService().AuthorizeAsync(user, resource: null, EntraAuthExtensions.ReadPolicy)).Succeeded;

    [Theory]
    [InlineData("Entra:TenantId")]
    [InlineData("Entra:ClientId")]
    public void it_should_require_tenant_and_client_ids(string missingKey)
    {
        var configuration = missingKey == "Entra:TenantId" ? CreateConfiguration(tenantId: null) : CreateConfiguration(clientId: null);

        var exception = Assert.Throws<ServerConfigurationException>(() => new ServiceCollection().AddEntraAuth(configuration));

        Assert.Equal($"{missingKey} must be set when Auth:Mode is 'Entra'.", exception.Message);
    }

    [Theory]
    [InlineData(null, "api://client-id/mcp.read")]
    [InlineData("", "api://client-id/mcp.read")]
    [InlineData("https://trading.example.com/mcp", "https://trading.example.com/mcp/mcp.read")]
    public void it_should_advertise_the_scope_under_the_application_id_uri(string? applicationIdUri, string expectedScope)
    {
        var options = new ServiceCollection().AddLogging()
            .AddEntraAuth(CreateConfiguration(applicationIdUri: applicationIdUri)).BuildServiceProvider()
            .GetRequiredService<IOptionsMonitor<McpAuthenticationOptions>>()
            .Get(McpAuthenticationDefaults.AuthenticationScheme);

        Assert.Equal([expectedScope], options.ResourceMetadata!.ScopesSupported);
    }

    [Fact]
    public async Task it_should_authorize_users_with_the_required_scope_or_a_trading_role()
    {
        Assert.True(await IsAuthorized(CreateAuthenticatedUser(new Claim("scp", "openid mcp.read profile"))));
        Assert.True(await IsAuthorized(CreateAuthenticatedUser(new Claim("roles", "Trader"))));
        Assert.True(await IsAuthorized(CreateAuthenticatedUser(new Claim("roles", "Compliance"))));
        Assert.False(await IsAuthorized(CreateAuthenticatedUser(new Claim("roles", "Mcp.Read.All"))));
        Assert.False(await IsAuthorized(CreateAuthenticatedUser(new Claim("scp", "openid"))));
    }

    [Fact]
    public async Task it_should_not_authorize_anonymous_users_even_with_the_required_scope()
    {
        var anonymousUser = new ClaimsPrincipal(new ClaimsIdentity([new Claim("scp", "mcp.read")]));

        Assert.False(await IsAuthorized(anonymousUser));
    }
}
