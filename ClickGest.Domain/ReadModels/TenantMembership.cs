namespace ClickGest.Domain.ReadModels
{
    /// <summary>
    /// Membership projection resolved on the server from <c>Security.tenant_users</c>.
    /// The role join is constrained to the same tenant so a cross-tenant role can never
    /// be treated as valid.
    /// </summary>
    public sealed record TenantMembership(
        Guid TenantId,
        string TenantName,
        Guid? RoleId,
        string? RoleName,
        bool IsRoleActive,
        bool IsTenantActive)
    {
        public bool IsUsable => RoleId.HasValue && IsRoleActive && IsTenantActive;
    }
}
