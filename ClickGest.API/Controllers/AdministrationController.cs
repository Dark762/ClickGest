using System.ComponentModel.DataAnnotations;
using ClickGest.Application.Common;
using ClickGest.Application.Features.Administration;
using ClickGest.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClickGest.API.Controllers;

[ApiController]
[Authorize]
[Route("api/tenant/admin")]
public sealed class TenantAdministrationController(ITenantContext tenant, IAdministrationStore store) : ControllerBase
{
    private bool Owner => tenant.RoleName == RoleNames.Owner;
    [HttpGet("members"), Authorize(Policy = PermissionCodes.UsersRead)]
    public async Task<IActionResult> Members() => Ok(await store.GetMembersAsync(tenant.TenantId));
    [HttpGet("invitations"), Authorize(Policy = PermissionCodes.UsersRead)]
    public async Task<IActionResult> Invitations() => Ok(await store.GetInvitationsAsync(tenant.TenantId));
    [HttpPost("roles"), Authorize(Policy = PermissionCodes.RolesManage)]
    public async Task<IActionResult> CreateRole(CreateRoleRequest request)
    {
        if (!Owner) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 50 || request.Permissions is null) return BadRequest();
        var id = await store.CreateRoleAsync(tenant.TenantId, tenant.UserId, request);
        return id is null ? BadRequest() : StatusCode(201, id);
    }
    [HttpPost("invitations"), Authorize(Policy = PermissionCodes.UsersManage), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Invite(InviteRequest request)
    {
        if (!Owner) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 150 || !new EmailAddressAttribute().IsValid(request.Email)) return BadRequest();
        var result = await store.InviteAsync(tenant.TenantId, tenant.UserId, request);
        return result is null ? NotFound() : StatusCode(201, result);
    }
    [HttpPut("members/{userId:guid}/role"), Authorize(Policy = PermissionCodes.UsersManage)]
    public async Task<IActionResult> Assign(Guid userId, AssignRoleRequest request)
    {
        if (!Owner) return Forbid();
        return await store.AssignRoleAsync(tenant.TenantId, tenant.UserId, userId, request.RoleId) ? NoContent() : NotFound();
    }
    [HttpDelete("members/{userId:guid}"), Authorize(Policy = PermissionCodes.UsersManage)]
    public async Task<IActionResult> Remove(Guid userId)
    {
        if (!Owner) return Forbid();
        return await store.RemoveMemberAsync(tenant.TenantId, tenant.UserId, userId) ? NoContent() : NotFound();
    }
    [HttpDelete("invitations/{id:guid}"), Authorize(Policy = PermissionCodes.UsersManage)]
    public async Task<IActionResult> Cancel(Guid id)
    {
        if (!Owner) return Forbid();
        return await store.CancelInviteAsync(tenant.TenantId, tenant.UserId, id) ? NoContent() : NotFound();
    }
    [HttpPost("invitations/accept"), AllowAnonymous, EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Accept(AcceptInviteRequest request)
    {
        if (string.IsNullOrEmpty(request.Token) || request.Token.Length != 64 || string.IsNullOrEmpty(request.Password) ||
           request.Password.Length < 8 || System.Text.Encoding.UTF8.GetByteCount(request.Password) > 72 || request.FullName?.Length > 100) return BadRequest();
        return await store.AcceptAsync(request) ? NoContent() : BadRequest(new ProblemDetails { Title = "Invitación no válida o no disponible" });
    }
}

[ApiController]
[Authorize(Policy = "platform.admin")]
[Route("api/platform")]
public sealed class PlatformAdministrationController(ITenantContext tenant, IAdministrationStore store) : ControllerBase
{
    // The UI can discover its own access without fetching any customer data.
    // The controller's platform.admin policy is evaluated on every request.
    [HttpGet("access")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Access() => NoContent();

    [HttpGet("customers")]
    public async Task<IActionResult> Customers([FromQuery] int offset = 0) => Ok(await store.GetCustomersAsync(tenant.UserId, offset));
    [HttpGet("plans")]
    public async Task<IActionResult> Plans() => Ok(await store.GetPlansAsync(tenant.UserId));
    [HttpPut("customers/{id:guid}/subscription")]
    public async Task<IActionResult> Subscription(Guid id, SetSubscriptionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.PlanId) || request.PlanId.Length > 20 ||
           request.StatusId is not ("trialing" or "active" or "past_due" or "unpaid" or "canceled") ||
           (request.StatusId == "trialing" && request.EndDate is null)) return BadRequest();
        return await store.SetSubscriptionAsync(tenant.UserId, id, request) ? NoContent() : NotFound();
    }
    [HttpPut("customers/{id:guid}/status")]
    public async Task<IActionResult> SetCustomerStatus(Guid id, SetCustomerStatusRequest request) =>
        await store.SetCustomerStatusAsync(tenant.UserId, id, request.IsActive) ? NoContent() : NotFound();
}
