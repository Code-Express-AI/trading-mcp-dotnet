using System.Security.Claims;

namespace TradingMcp.Auth;

/// <summary>
/// The two roles a caller can have. A trader sees their own clients and no KYC notes; compliance sees every client,
/// including those behind the information barrier, and can search KYC notes. A static token gets its role from
/// Mcp:Tokens:&lt;name&gt;:Role, an Entra caller from the token's "roles" claim (the app roles Trader and Compliance).
/// </summary>
public static class CallerRoles
{
    public const string Trader = "Trader";
    public const string Compliance = "Compliance";

    public static readonly string[] All = [Trader, Compliance];

    /// <summary>The caller's trading roles, in a fixed order. Other roles a token may carry are ignored.</summary>
    public static IReadOnlyList<string> GetRoles(this ClaimsPrincipal? user) =>
        user is null
            ? []
            : [.. All.Where(role => user.Identities.Any(identity => identity.FindAll(identity.RoleClaimType).Any(claim => claim.Value == role)))];

    /// <summary>The caller's one role, or null with none or more than one (RoleCheckMiddleware refuses both).</summary>
    public static string? GetRole(this ClaimsPrincipal? user) => user.GetRoles() is [var role] ? role : null;
}
