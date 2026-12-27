namespace ClickGest.Application.Common
{
    /// <summary>
    /// Resolved on the server for the current request from the authenticated identity
    /// and a live <c>TenantUser</c> membership. It is never populated from the request
    /// body, route or headers.
    /// </summary>
    public interface ITenantContext
    {
        bool IsResolved { get; }
        bool IsBillingOnly => false;
        // A platform session has identity but no tenant or tenant permissions.
        bool IsPlatformSession { get; }
        Guid UserId { get; }
        Guid TenantId { get; }
        Guid SessionId { get; }
        Guid RoleId { get; }
        string RoleName { get; }
        string Email { get; }
        IReadOnlyCollection<string> Permissions { get; }
    }
}
