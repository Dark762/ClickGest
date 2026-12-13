using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using System;
using System.Collections.Generic;
using System.Data;
using System.Text;

namespace ClickGest.Infrastructure.Persistence
{
    public class UnitOfWork : IUnitOfWork
    {
        private readonly IDbConnectionFactory _connectionFactory;
        private IDbConnection? _connection;
        private IDbTransaction? _transaction;


        public ICustomerRepository Customers { get; }
        public ITenantRepository Tenants { get; }
        public IUserRepository Users { get; }
        public ITenantUserRepository TenantUsers { get; }
        public IRoleRepository Roles { get; }
        public IAuditLogRepository AuditLogs { get; }
        public IUserSessionRepository UserSessions { get; }

        public IDbTransaction? Transaction => _transaction;

        public UnitOfWork(
        IDbConnectionFactory connectionFactory,
        ICustomerRepository customers,
        ITenantRepository tenants,
        IUserRepository users,
        ITenantUserRepository tenantUsers,
        IRoleRepository roles,
        IAuditLogRepository auditLogs,
        IUserSessionRepository userSessions)
        {
            _connectionFactory = connectionFactory;
            Customers = customers;
            Tenants = tenants;
            Users = users;
            TenantUsers = tenantUsers;
            Roles = roles;
            AuditLogs = auditLogs;
            UserSessions = userSessions;
        }

        public async Task BeginTransactionAsync()
        {
            _connection = await _connectionFactory.CreateConnectionAsync();
            _transaction = _connection.BeginTransaction();
        }

        public Task CommitAsync()
        {
            if (_transaction is null)
            {
                return Task.CompletedTask;
            }

            try
            {
                _transaction.Commit();
            }
            finally
            {
                Dispose();
            }

            return Task.CompletedTask;
        }

        public Task RollbackAsync()
        {
            if (_transaction is null)
            {
                return Task.CompletedTask;
            }

            try
            {
                _transaction.Rollback();
            }
            finally
            {
                Dispose();
            }

            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _transaction?.Dispose();
            _connection?.Dispose();
            _transaction = null;
            _connection = null;
        }

        
    }
}
