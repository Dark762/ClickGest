using ClickGest.Domain.Entities;
using ClickGest.Domain.ReadModels;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface IUnitOfWork : IDisposable
    {
        ICustomerRepository Customers { get; }
        ITenantRepository Tenants { get; }
        IUserRepository Users { get; }
        ITenantUserRepository TenantUsers { get; }
        IRoleRepository Roles { get; }
        IAuditLogRepository AuditLogs { get; }
        IUserSessionRepository UserSessions { get; }

        IDbTransaction? Transaction { get; }

        Task BeginTransactionAsync();
        Task CommitAsync();
        Task RollbackAsync();
    }
}
