namespace ClickGest.Application.Features.Administration;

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
