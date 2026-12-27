using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace App.Shared.Services;

/// <summary>UI visibility and routing only; the API is the security authority.</summary>
public sealed class PlatformAccessRequirement : IAuthorizationRequirement
{
    public const string PolicyName = "platform.admin";
}

public sealed class PlatformAccessHandler(AuthSession session) : AuthorizationHandler<PlatformAccessRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PlatformAccessRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            context.User.FindFirst("session_scope")?.Value != "platform" ||
            !Guid.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId) ||
            session.User?.Id != userId || !session.IsPlatformSession || session.Tenant is not null)
            return;

        if (await session.CheckPlatformAccessAsync(userId))
            context.Succeed(requirement);
    }
}
