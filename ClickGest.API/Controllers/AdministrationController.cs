using System.ComponentModel.DataAnnotations;
using ClickGest.Application.Common;
using ClickGest.Application.Features.Accounts;
using ClickGest.Application.Features.Administration;
using ClickGest.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ClickGest.API.Controllers;

[ApiController]
[Authorize]
[Route("api/tenant/admin")]
public sealed class TenantAdministrationController(ITenantContext tenant, IAdministrationStore store, IAccountTokenDelivery delivery, ILogger<TenantAdministrationController> logger) : ControllerBase
{
    private bool Owner => tenant.RoleName == RoleNames.Owner;
    private bool Manager => Owner || tenant.RoleName == "CG:Administrator";
    [HttpGet("members"), Authorize(Policy = PermissionCodes.UsersRead)]
    public async Task<IActionResult> Members() => Ok(await store.GetMembersAsync(tenant.TenantId));

    [HttpGet("members/page"), Authorize(Policy = PermissionCodes.UsersRead)]
    public async Task<IActionResult> MembersPage([FromQuery] int offset = 0, [FromQuery] int limit = 25, [FromQuery] string? search = null)
    {
        if(offset<0 || limit<1 || limit>100 || (search?.Length??0)>200) return BadRequest();
        return Ok(await store.GetMembersPageAsync(tenant.TenantId,offset,limit,search??""));
    }
    [HttpGet("invitations"), Authorize(Policy = PermissionCodes.UsersRead)]
    public async Task<IActionResult> Invitations() => Ok(await store.GetInvitationsAsync(tenant.TenantId));

    [HttpGet("invitations/page"), Authorize(Policy = PermissionCodes.UsersRead)]
    public async Task<IActionResult> InvitationsPage([FromQuery] int offset = 0, [FromQuery] int limit = 25)
    {
        if(offset<0 || limit<1 || limit>100) return BadRequest();
        return Ok(await store.GetInvitationsPageAsync(tenant.TenantId,offset,limit));
    }
    [HttpGet("role-catalog"), Authorize(Policy = PermissionCodes.RolesRead)]
    public async Task<IActionResult> Roles() => Ok(await store.GetRoleCatalogAsync(tenant.TenantId, tenant.Permissions.Contains(PermissionCodes.UsersRead)));

    [HttpPut("roles/{id:guid}"), Authorize(Policy = PermissionCodes.RolesManage)]
    public async Task<IActionResult> UpdateRole(Guid id, CreateRoleRequest request)
    {
        if (!Manager) return Forbid();
        if (!RoleCatalog.IsValid(request)) return BadRequest();
        return await store.UpdateRoleAsync(tenant.TenantId, tenant.UserId, id, request) ? NoContent() : BadRequest();
    }

    [HttpPut("roles/{id:guid}/state"), Authorize(Policy = PermissionCodes.RolesManage)]
    public async Task<IActionResult> SetRoleState(Guid id, SetRoleStateRequest request)
    {
        if (!Manager) return Forbid();
        return await store.SetRoleStateAsync(tenant.TenantId, tenant.UserId, id, request.IsActive) switch
        {
            RoleStateResult.Updated => NoContent(),
            RoleStateResult.InUse => Conflict(new ProblemDetails { Title = "El rol está en uso. Reasigna sus usuarios y cancela las invitaciones pendientes antes de archivarlo." }),
            _ => NotFound()
        };
    }

    [HttpDelete("roles/{id:guid}"), Authorize(Policy = PermissionCodes.RolesManage)]
    public async Task<IActionResult> DeleteRole(Guid id)
    {
        if (!Manager) return Forbid();
        return await store.DeleteRoleAsync(tenant.TenantId, tenant.UserId, id) switch
        {
            RoleStateResult.Updated => NoContent(),
            RoleStateResult.InUse => Conflict(new ProblemDetails { Title = "El rol tiene uso actual o histórico. Reasigna sus usuarios y archívalo en lugar de eliminarlo." }),
            _ => NotFound()
        };
    }

    [HttpPost("roles"), Authorize(Policy = PermissionCodes.RolesManage)]
    public async Task<IActionResult> CreateRole(CreateRoleRequest request)
    {
        if (!Manager) return Forbid();
        if (!RoleCatalog.IsValid(request)) return BadRequest();
        var id = await store.CreateRoleAsync(tenant.TenantId, tenant.UserId, request);
        return id is null ? BadRequest() : StatusCode(201, id);
    }
    [HttpPost("invitations"), Authorize(Policy = PermissionCodes.UsersManage), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Invite(InviteRequest request)
    {
        if (!Manager) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 150 || !new EmailAddressAttribute().IsValid(request.Email.Trim())) return BadRequest();
        if (!delivery.IsConfigured) return StatusCode(503, new ProblemDetails { Title = "El correo no está configurado." });
        var attempt = await store.InviteAsync(tenant.TenantId, tenant.UserId, request);
        if (attempt.Issue is InvitationIssue.CapacityReached or InvitationIssue.SubscriptionUnavailable or InvitationIssue.AlreadyMember or InvitationIssue.AlreadyPending)
            return InvitationConflict(attempt.Issue);
        if (attempt.Invitation is not { } result) return NotFound();
        try
        {
            await delivery.SendAsync(request.Email.Trim().ToLowerInvariant(), "invitation", result.Token);
            // The one-time token is delivered only to the invited email address.
            return StatusCode(201, new InvitationSentDto(result.Id, result.ExpiresAt));
        }
        catch
        {
            // Do not log addresses or tokens. Cancel an undeliverable invitation.
            logger.LogWarning("No se pudo enviar la invitación {InvitationId}.", result.Id);
            await store.CancelInviteAsync(tenant.TenantId, tenant.UserId, result.Id);
            return StatusCode(503, new ProblemDetails { Title = "No se pudo enviar el correo. Comprueba la configuración SMTP." });
        }
    }
    [HttpPut("members/{userId:guid}/role"), Authorize(Policy = PermissionCodes.UsersManage)]
    public async Task<IActionResult> Assign(Guid userId, AssignRoleRequest request)
    {
        if (!Manager) return Forbid();
        return await store.AssignRoleAsync(tenant.TenantId, tenant.UserId, userId, request.RoleId) ? NoContent() : NotFound();
    }
    [HttpPut("members/{userId:guid}/roles"), Authorize(Policy = PermissionCodes.UsersManage)]
    public async Task<IActionResult> AssignRoles(Guid userId, AssignRolesRequest request)
    {
        if (!Manager) return Forbid();
        return await store.AssignRolesAsync(tenant.TenantId, tenant.UserId, userId, request) ? NoContent() : BadRequest();
    }
    [HttpDelete("members/{userId:guid}"), Authorize(Policy = PermissionCodes.UsersManage)]
    public async Task<IActionResult> Remove(Guid userId)
    {
        if (!Manager) return Forbid();
        return await store.RemoveMemberAsync(tenant.TenantId, tenant.UserId, userId) ? NoContent() : NotFound();
    }
    [HttpDelete("invitations/{id:guid}"), Authorize(Policy = PermissionCodes.UsersManage)]
    public async Task<IActionResult> Cancel(Guid id)
    {
        if (!Manager) return Forbid();
        return await store.CancelInviteAsync(tenant.TenantId, tenant.UserId, id) ? NoContent() : NotFound();
    }
    [HttpGet("ownership"), ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Ownership()
    {
        if (!tenant.IsResolved || tenant.IsPlatformSession || tenant.IsBillingOnly) return Forbid();
        // Return JSON even if there is no request; avoid implicit 204 for a null body.
        return Ok(new { Pending = await store.GetOwnershipAsync(tenant.TenantId, tenant.UserId) });
    }
    [HttpPost("ownership"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> RequestOwnership(OwnershipRequest request)
    {
        if (!tenant.IsResolved || !Owner) return Forbid();
        if (request.UserId == tenant.UserId || !ValidPassword(request.Password)) return BadRequest();
        if (!delivery.IsConfigured) return StatusCode(503, new ProblemDetails { Title = "El correo no está configurado." });
        var result = await store.RequestOwnershipAsync(tenant.TenantId, tenant.UserId, request);
        if (result is null) return Conflict(new ProblemDetails { Title = "No se pudo iniciar la transferencia. Comprueba la contraseña y el usuario seleccionado." });
        try
        {
            await delivery.SendAsync(result.Email, "ownership_transfer", result.Token);
            return NoContent();
        }
        catch
        {
            logger.LogWarning("No se pudo enviar la solicitud de propiedad {RequestId}.", result.Id);
            await store.CancelOwnershipAsync(tenant.TenantId, tenant.UserId, result.Id);
            return StatusCode(503, new ProblemDetails { Title = "No se pudo enviar el correo." });
        }
    }
    [HttpPost("ownership/accept"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> AcceptOwnership(OwnershipAcceptance request)
    {
        if (!tenant.IsResolved || tenant.IsPlatformSession || tenant.IsBillingOnly) return Forbid();
        if (!ValidInvitationToken(request.Token) || !ValidPassword(request.Password)) return BadRequest();
        return await store.AcceptOwnershipAsync(tenant.TenantId, tenant.UserId, request) ? NoContent() :
            Conflict(new ProblemDetails { Title = "Solicitud no disponible o contraseña incorrecta." });
    }
    [HttpDelete("ownership/{id:guid}"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> CancelOwnership(Guid id)
    {
        if (!tenant.IsResolved || tenant.IsPlatformSession || tenant.IsBillingOnly) return Forbid();
        return await store.CancelOwnershipAsync(tenant.TenantId, tenant.UserId, id) ? NoContent() : NotFound();
    }
    private static bool ValidPassword(string? value) => !string.IsNullOrWhiteSpace(value) && System.Text.Encoding.UTF8.GetByteCount(value) <= 72;

    private IActionResult InvitationConflict(InvitationIssue issue)
    {
        var (code, title) = issue switch
        {
            InvitationIssue.CapacityReached => ("invitation_capacity_reached", "La empresa no dispone de plazas de usuario."),
            InvitationIssue.AlreadyMember => ("invitation_already_member", "Este usuario ya pertenece a tu empresa. Puedes cambiar su rol desde la pestaña Usuarios."),
            InvitationIssue.AlreadyPending => ("invitation_already_pending", "Este correo ya tiene una invitación pendiente en tu empresa. Espera a que la acepte o cancela la invitación anterior para enviar una nueva."),
            _ => ("invitation_subscription_unavailable", "La suscripción de la empresa no está activa.")
        };
        var problem = new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = title };
        problem.Extensions["code"] = code;
        return Conflict(problem);
    }

    private IActionResult AcceptanceResponse(InvitationIssue issue) => issue switch
    {
        InvitationIssue.None => NoContent(),
        InvitationIssue.CapacityReached or InvitationIssue.SubscriptionUnavailable => InvitationConflict(issue),
        _ => BadRequest(new ProblemDetails { Title = "Invitación no válida o no disponible" })
    };

    private static bool ValidInvitationToken(string? token) =>
        token is { Length: 64 } && token.All(Uri.IsHexDigit);

    [HttpPost("invitations/preview"), AllowAnonymous, EnableRateLimiting("sensitive")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> PreviewInvitation(InvitationTokenRequest request)
    {
        if (!ValidInvitationToken(request.Token)) return NotFound();
        var preview = await store.PreviewInviteAsync(request.Token);
        return preview.Issue switch
        {
            InvitationIssue.None => Ok(preview.Preview),
            InvitationIssue.CapacityReached or InvitationIssue.SubscriptionUnavailable => InvitationConflict(preview.Issue),
            _ => NotFound()
        };
    }

    [HttpPost("invitations/accept-session"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> AcceptWithSession(AcceptSessionInviteRequest request)
    {
        if (!tenant.IsResolved || !ValidInvitationToken(request.Token) || request.FullName?.Length > 100)
            return BadRequest();
        // The user ID comes exclusively from the validated session, never from the client.
        return AcceptanceResponse(await store.AcceptAsync(new AcceptInviteRequest(request.Token, "", request.FullName), tenant.UserId));
    }

    [HttpPost("invitations/accept"), AllowAnonymous, EnableRateLimiting("sensitive")]
    public async Task<IActionResult> Accept(AcceptInviteRequest request)
    {
        if (!ValidInvitationToken(request.Token) || string.IsNullOrEmpty(request.Password) ||
           request.Password.Length < 8 || System.Text.Encoding.UTF8.GetByteCount(request.Password) > 72 || request.FullName?.Length > 100) return BadRequest();
        return AcceptanceResponse(await store.AcceptAsync(request));
    }
}

[ApiController]
[Authorize]
[Route("api/tenant/subscription")]
public sealed class BillingController(ITenantContext tenant, IAdministrationStore store) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Overview()
    {
        if (tenant.IsPlatformSession || !tenant.IsResolved && !tenant.IsBillingOnly) return Forbid();
        var result=await store.GetBillingAsync(tenant.TenantId,tenant.UserId);
        return result is null ? Forbid() : Ok(result);
    }
    [HttpPost("requests"), EnableRateLimiting("sensitive")]
    public async Task<IActionResult> RequestChange(RequestPlanChange request)
    {
        if (tenant.IsPlatformSession || !tenant.IsResolved && !tenant.IsBillingOnly ||
            !await store.IsBillingHolderAsync(tenant.TenantId,tenant.UserId)) return Forbid();
        if (string.IsNullOrWhiteSpace(request.PlanId) || request.PlanId.Length>20) return BadRequest();
        return await store.RequestPlanAsync(tenant.TenantId,tenant.UserId,request.PlanId) ? NoContent() :
            Conflict(new ProblemDetails { Title="Plan no disponible o ya existe una solicitud pendiente." });
    }
}
[ApiController]
[Authorize(Policy = "platform.admin")]
[Route("api/platform")]
public sealed class PlatformAdministrationController(ITenantContext tenant, IAdministrationStore store, IAccountTokenDelivery delivery, ILogger<PlatformAdministrationController> logger) : ControllerBase
{
    // The UI can discover its own access without fetching any customer data.
    // The controller's platform.admin policy is evaluated on every request.
    [HttpGet("access")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Access() => NoContent();

    [HttpGet("metrics"), ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public async Task<IActionResult> Metrics()
    {
        var metrics=await store.GetPlatformMetricsAsync(tenant.UserId);
        return metrics is null?Forbid():Ok(metrics);
    }

    [HttpGet("subscription-requests")]
    public async Task<IActionResult> SubscriptionRequests() => Ok(await store.GetPlanRequestsAsync(tenant.UserId));

    [HttpGet("subscription-requests/page")]
    public async Task<IActionResult> SubscriptionRequestsPage([FromQuery] int offset = 0, [FromQuery] int limit = 25)
    {
        if(offset<0 || limit<1 || limit>100) return BadRequest();
        return Ok(await store.GetPlanRequestsPageAsync(tenant.UserId,offset,limit));
    }
    [HttpPut("subscription-requests/{id:guid}")]
    public async Task<IActionResult> ResolveSubscription(Guid id, ResolvePlanChange request)
    {
        if (request.Approve && (request.EndDate is null || request.EndDate<=DateTimeOffset.UtcNow)) return BadRequest();
        var result=await store.ResolvePlanAsync(tenant.UserId,id,request);
        if(result is null) return Conflict(new ProblemDetails { Title="Solicitud no disponible, plan modificado o límites excedidos." });
        bool notificationSent=false;
        try
        {
            await delivery.SendAsync(result.Email,request.Approve?"subscription_approved":"subscription_rejected",result.PlanName);
            notificationSent=true;
        }
        catch { logger.LogWarning("No se pudo notificar la resolución de solicitud {RequestId}.",id); }
        return Ok(new { NotificationSent=notificationSent });
    }
    [HttpGet("customers")]
    public async Task<IActionResult> Customers([FromQuery] int offset = 0) => Ok(await store.GetCustomersAsync(tenant.UserId, offset));

    [HttpGet("customers/page")]
    public async Task<IActionResult> CustomersPage([FromQuery] int offset = 0, [FromQuery] int limit = 25, [FromQuery] string? search = null, [FromQuery] string access = "all", [FromQuery] string status = "all")
    {
        if(offset<0 || limit<1 || limit>100 || (search?.Length??0)>200 || access is not ("all" or "active" or "suspended") || status is not ("all" or "trialing" or "active" or "past_due" or "unpaid" or "canceled")) return BadRequest();
        return Ok(await store.GetCustomersPageAsync(tenant.UserId,offset,limit,search??"",access,status));
    }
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
