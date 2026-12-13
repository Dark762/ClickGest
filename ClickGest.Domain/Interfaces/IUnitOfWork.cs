using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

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

        IDbTransaction? Transaction { get; }

        Task BeginTransactionAsync();
        Task CommitAsync();
        Task RollbackAsync();
    }
}
