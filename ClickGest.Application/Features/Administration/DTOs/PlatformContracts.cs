namespace ClickGest.Application.Features.Administration;

public sealed record CustomerAdminDto(Guid Id, string FullName, string ContactEmail, string? PlanId, string? StatusId, bool IsActive,
    DateTimeOffset? SubscriptionEndDate = null, DateTimeOffset? TrialEndDate = null);

public sealed record SetCustomerStatusRequest(bool IsActive);

public sealed record PlatformMetrics(int Customers,int EnabledCustomers,int SuspendedCustomers,int TrialCustomers,int Companies,int Users,int ActiveSubscriptions,int PendingRequests,decimal EstimatedMonthly);
