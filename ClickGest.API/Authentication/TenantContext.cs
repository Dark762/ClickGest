using ClickGest.Application.Common;

namespace ClickGest.API.Authentication
{
    /// <summary>
    /// Request-scoped tenant context. It is populated by
    /// <see cref="TenantContextMiddleware"/> after validating the JWT session and the
    /// live TenantUser membership.
    /// </summary>
    public sealed class TenantContext : ITenantContext
    {
        public bool IsPlatformSession { get; private set; }
        public bool IsBillingOnly { get; private set; }
        public void ResolveBilling(Guid userId,Guid tenantId,Guid sessionId,string email)
        {
            UserId=userId;TenantId=tenantId;SessionId=sessionId;Email=email;IsBillingOnly=true;
        }
        public bool IsResolved { get; private set; }
        public Guid UserId { get; private set; }
        public Guid TenantId { get; private set; }
        public Guid SessionId { get; private set; }
        public Guid RoleId { get; private set; }
        public string RoleName { get; private set; } = string.Empty;
        public string Email { get; private set; } = string.Empty;
        public IReadOnlyCollection<string> Permissions { get; private set; } = Array.Empty<string>();

        public void ResolvePlatform(Guid userId, Guid sessionId, string email)
        {
            UserId = userId;
            SessionId = sessionId;
            Email = email;
            IsPlatformSession = true;
        }

        public void Resolve(
            Guid userId,
            Guid tenantId,
            Guid sessionId,
            Guid roleId,
            string roleName,
            string email,
            IReadOnlyCollection<string> permissions)
        {
            UserId = userId;
            TenantId = tenantId;
            SessionId = sessionId;
            RoleId = roleId;
            RoleName = roleName;
            Email = email;
            Permissions = permissions;
            IsResolved = true;
        }
    }
}
