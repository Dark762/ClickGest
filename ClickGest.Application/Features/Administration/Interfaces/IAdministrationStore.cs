namespace ClickGest.Application.Features.Administration;

public interface IAdministrationStore
{
    Task<OwnershipPending?> GetOwnershipAsync(Guid tenantId, Guid actor);
    Task<OwnershipDelivery?> RequestOwnershipAsync(Guid tenantId, Guid actor, OwnershipRequest request);
    Task<bool> AcceptOwnershipAsync(Guid tenantId, Guid actor, OwnershipAcceptance request);
    Task<bool> CancelOwnershipAsync(Guid tenantId, Guid actor, Guid id);
    Task<bool> IsBillingHolderAsync(Guid tenantId, Guid userId, bool restricted = false);
    Task<BillingOverview?> GetBillingAsync(Guid tenantId, Guid actor);
    Task<bool> RequestPlanAsync(Guid tenantId, Guid actor, string planId);
    Task<IReadOnlyList<BillingRequest>> GetPlanRequestsAsync(Guid actor);
    Task<AdminPage<BillingRequest>> GetPlanRequestsPageAsync(Guid actor, int offset, int limit);
    Task<BillingResolution?> ResolvePlanAsync(Guid actor, Guid id, ResolvePlanChange request);
    Task<PlatformMetrics?> GetPlatformMetricsAsync(Guid actor);
    Task<bool> IsPlatformAdminAsync(Guid userId);
    Task<IReadOnlyList<CustomerAdminDto>> GetCustomersAsync(Guid actor, int offset);
    Task<AdminPage<CustomerAdminDto>> GetCustomersPageAsync(Guid actor, int offset, int limit, string search, string access, string status);
    Task<IReadOnlyList<PlanDto>> GetPlansAsync(Guid actor);
    Task<IReadOnlyList<BillingPlan>> GetPublicPlansAsync();
    Task<bool> SetSubscriptionAsync(Guid actor, Guid customerId, SetSubscriptionRequest request);
    Task<bool> SetCustomerStatusAsync(Guid actor, Guid customerId, bool active);
    Task<IReadOnlyList<MemberDto>> GetMembersAsync(Guid tenantId);
    Task<AdminPage<MemberDto>> GetMembersPageAsync(Guid tenantId, int offset, int limit, string search);
    Task<IReadOnlyList<InvitationDto>> GetInvitationsAsync(Guid tenantId);
    Task<AdminPage<InvitationDto>> GetInvitationsPageAsync(Guid tenantId, int offset, int limit);
    Task<RoleCatalogDto> GetRoleCatalogAsync(Guid tenantId, bool includeMemberCounts = false);
    Task<bool> UpdateRoleAsync(Guid tenantId, Guid actor, Guid roleId, CreateRoleRequest request);
    Task<Guid?> CreateRoleAsync(Guid tenantId, Guid actor, CreateRoleRequest request);
    Task<InviteAttempt> InviteAsync(Guid tenantId, Guid actor, InviteRequest request);
    Task<InvitationPreviewResult> PreviewInviteAsync(string token);
    Task<InvitationIssue> AcceptAsync(AcceptInviteRequest request, Guid? authenticatedUserId = null);
    Task<RoleStateResult> DeleteRoleAsync(Guid tenantId, Guid actor, Guid roleId);
    Task<RoleStateResult> SetRoleStateAsync(Guid tenantId, Guid actor, Guid roleId, bool active);
    Task<bool> AssignRolesAsync(Guid tenantId, Guid actor, Guid userId, AssignRolesRequest request);
    Task<bool> AssignRoleAsync(Guid tenantId, Guid actor, Guid userId, Guid roleId);
    Task<bool> RemoveMemberAsync(Guid tenantId, Guid actor, Guid userId);
    Task<bool> CancelInviteAsync(Guid tenantId, Guid actor, Guid inviteId);
}
