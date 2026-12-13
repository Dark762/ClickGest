namespace ClickGest.Domain.ReadModels
{
    /// <summary>
    /// Tenant-scoped role projection. Every query that returns it must receive the
    /// tenant id explicitly; there is no tenant-agnostic role listing.
    /// </summary>
    public sealed record RoleSummary(
        Guid Id,
        Guid TenantId,
        string Name,
        string? Description,
        bool IsActive);
}
