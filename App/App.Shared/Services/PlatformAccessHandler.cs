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
            !Guid.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId) ||
            session.User?.Id != userId || session.Tenant?.Id is not Guid tenantId)
            return;

        if (await session.CheckPlatformAccessAsync(userId, tenantId))
            context.Succeed(requirement);
    }
}
