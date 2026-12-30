namespace ClickGest.Application.Features.Auth
{
    public sealed record UserSummary(Guid Id, string Email, string FullName);

    public sealed record TenantSummary(
        Guid Id,
        string CommercialName,
        Guid RoleId,
        string RoleName,
        IReadOnlyCollection<string> Permissions);

    public sealed record TenantOption(Guid Id, string CommercialName, Guid RoleId, string RoleName);

    /// <summary>
    /// Login/refresh response. When <paramref name="RequiresTenantSelection"/> is true,
    /// the credentials were valid but the user belongs to several companies and no
    /// tenant was selected; no token is issued in that case.
    /// </summary>
    public sealed record LoginResponse(
        bool RequiresTenantSelection,
        string? AccessToken,
        DateTimeOffset? AccessTokenExpiresAt,
        string? RefreshToken,
        DateTimeOffset? RefreshTokenExpiresAt,
        UserSummary User,
        TenantSummary? Tenant,
        IReadOnlyList<TenantOption> AvailableTenants,
        bool RequiresOnboarding = false,
        string? OnboardingToken = null,
        bool IsPlatformSession = false, bool CanManageSubscription = false, bool IsBillingOnly = false)
    {
        public static LoginResponse OnboardingRequired(UserSummary user) =>
            new(false, null, null, null, null, user, null, Array.Empty<TenantOption>(), true);

        public static LoginResponse SelectionRequired(UserSummary user, IReadOnlyList<TenantOption> tenants) =>
            new(true, null, null, null, null, user, null, tenants);
    }

    public sealed record MeResponse(
        Guid UserId,
        string Email,
        string FullName,
        Guid? TenantId,
        string? TenantName,
        Guid? RoleId,
        string? RoleName,
        IReadOnlyCollection<string> Permissions,
        Guid SessionId,
        bool IsPlatformSession = false, bool CanManageSubscription = false, bool IsBillingOnly = false);
}
