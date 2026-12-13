namespace TradingMcp.Auth;

/// <summary>
/// Refuses a signed-in caller who doesn't have exactly one role, Trader or Compliance, with 403 and a message that
/// says why. None means nobody gave them a role. Both means there's no information barrier for them: a setup mistake,
/// usually privilege creep, where someone keeps an old role when they get a new one. Never treated as a trader by
/// default. A static token always has exactly one (checked at startup), so in practice this is about Entra, where app
/// roles are assigned one by one. RejectedRequestLogger logs the attempt.
/// </summary>
internal sealed class RoleCheckMiddleware(RequestDelegate next, ILogger<RoleCheckMiddleware> log)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated != true || context.User.GetRole() is not null)
        {
            await next(context);
            return;
        }

        var roles = context.User.GetRoles();
        var message = roles.Count == 0
            ? "Your account has no role. Ask your administrator to assign one: Trader or Compliance."
            : $"Your account has more than one role ({string.Join(", ", roles)}). Ask your administrator to assign one.";
        log.LogWarning("Refused caller {Caller}: {Message}", context.User.GetCallerId(), message);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsync(message);
    }
}
