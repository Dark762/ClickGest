using ClickGest.Application.Common;
using ClickGest.Application.Features.Administration;
using Microsoft.AspNetCore.Authorization;

namespace ClickGest.API.Authentication;

public sealed class PlatformAdminRequirement : IAuthorizationRequirement { }
public sealed class PlatformAdminHandler(ITenantContext tenant, IAdministrationStore store)
    : AuthorizationHandler<PlatformAdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PlatformAdminRequirement requirement)
    {
        if (tenant.IsPlatformSession && await store.IsPlatformAdminAsync(tenant.UserId))
            context.Succeed(requirement);
    }
}
