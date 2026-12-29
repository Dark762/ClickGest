namespace ClickGest.Application.Features.Administration;

public sealed record AdminPage<T>(IReadOnlyList<T> Rows, int Total, int Overall);
public sealed record MemberDto(Guid UserId, string Email, string FullName, Guid? RoleId, string? RoleName, bool IsBillingHolder, bool IsEligibleForOwnership, Guid[]? AdditionalRoleIds = null);
public sealed record InvitationDto(Guid Id, string Email, Guid? RoleId, string Status, DateTimeOffset ExpiresAt);
public enum InvitationIssue { None, Invalid, SubscriptionUnavailable, CapacityReached, AlreadyMember, AlreadyPending }
public sealed record InviteAttempt(InviteResult? Invitation, InvitationIssue Issue);
public sealed record InvitationPreviewResult(InvitationPreviewDto? Preview, InvitationIssue Issue);
public sealed record InviteResult(Guid Id, string Token, DateTimeOffset ExpiresAt);
public sealed record CustomerAdminDto(Guid Id, string FullName, string ContactEmail, string? PlanId, string? StatusId, bool IsActive,
    DateTimeOffset? SubscriptionEndDate = null, DateTimeOffset? TrialEndDate = null);
public sealed record CreateRoleRequest(string Name, string[] Permissions, string? Description = null);
public sealed record RoleDetailDto(Guid Id, string Name, string? Description, bool IsActive, string? TemplateCode, string[] Permissions, int? MemberCount = null, int? PendingInvitationCount = null, bool? HasUsageHistory = null, DateTime? CreatedAt = null);
public sealed record RolePermissionDto(string Code, string Module, string Label, string Description, bool Assignable);
public sealed record FutureRoleDto(string Name, string Description);
public sealed record RoleCatalogDto(IReadOnlyList<RoleDetailDto> Roles, IReadOnlyList<RolePermissionDto> Permissions, IReadOnlyList<FutureRoleDto> FutureRoles);
public sealed record InvitationSentDto(Guid Id, DateTimeOffset ExpiresAt);
public sealed record InviteRequest(string Email, Guid RoleId);
public sealed record InvitationTokenRequest(string Token);
public sealed record InvitationPreviewDto(string Email, string CompanyName, string RoleName, bool RequiresNewAccount, bool RequiresName);
public sealed record AcceptSessionInviteRequest(string Token, string? FullName);
public sealed record AcceptInviteRequest(string Token, string Password, string? FullName);
public sealed record AssignRoleRequest(Guid RoleId);
public sealed record AssignRolesRequest(Guid PrimaryRoleId, Guid[] AdditionalRoleIds);
public sealed record SetRoleStateRequest(bool IsActive);
public enum RoleStateResult { Updated, Invalid, InUse }
public sealed record SetCustomerStatusRequest(bool IsActive);
public sealed record PlanDto(string Id, string Name, int? MaxUsers, int? MaxTenants, decimal MonthlyPrice);
public sealed record SetSubscriptionRequest(string PlanId, string StatusId, DateTimeOffset? EndDate);


public sealed record BillingPlan(string Id, string Name, int? MaxUsers, int? MaxTenants, int? MaxProducts, decimal MonthlyPrice);
public sealed record BillingUsage(string CompanyName, int Users, int PendingInvitations, int Products);
public sealed record BillingRequest(Guid Id, string TargetPlanId, string Status, decimal MonthlyPrice, DateTime CreatedAt, DateTime? ResolvedAt, Guid CustomerId, string CustomerName, string? FromPlanId);
public sealed record SubscriptionEvent(string? PlanId,string? StatusId,DateTime? EndDate,bool IsActive,DateTime RecordedAt,string EventKind);
public sealed record BillingOverview(string? PlanId, string? Status, DateTime? EndDate, IReadOnlyList<BillingPlan> Plans, IReadOnlyList<BillingUsage> Usage, IReadOnlyList<BillingRequest> History, IReadOnlyList<SubscriptionEvent>? Events = null);
public sealed record RequestPlanChange(string PlanId);
public sealed record ResolvePlanChange(bool Approve, DateTimeOffset? EndDate);
public sealed record BillingResolution(string Email, string PlanName);

public sealed record PlatformMetrics(int Customers,int EnabledCustomers,int SuspendedCustomers,int TrialCustomers,int Companies,int Users,int ActiveSubscriptions,int PendingRequests,decimal EstimatedMonthly);

public sealed record OwnershipRequest(Guid UserId, string Password);
public sealed record OwnershipAcceptance(string Token, string Password);
public sealed record OwnershipDelivery(Guid Id, string Email, string Token);
public sealed record OwnershipPending(Guid Id, string OwnerName, string RecipientName, DateTime ExpiresAt, bool CanAccept, bool CanCancel);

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
