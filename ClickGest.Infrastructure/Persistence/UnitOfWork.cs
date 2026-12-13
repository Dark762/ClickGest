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

        public IDbTransaction? Transaction => _transaction;

        public UnitOfWork(
        IDbConnectionFactory connectionFactory,
        ICustomerRepository customers,
        ITenantRepository tenants,
        IUserRepository users,
        ITenantUserRepository tenantUsers)
        {
            _connectionFactory = connectionFactory;
            Customers = customers;
            Tenants = tenants;
            Users = users;
            TenantUsers = tenantUsers;
        }

        public async Task BeginTransactionAsync()
        {
            _connection = await _connectionFactory.CreateConnectionAsync();
            _transaction = _connection.BeginTransaction();
        }

        public async Task CommitAsync()
        {
            try
            {
                _transaction?.Commit();
            }
            finally
            {
                Dispose();
            }
        }

        public async Task RollbackAsync()
        {
            _transaction?.Rollback();
            Dispose();
        }

        public void Dispose()
        {
            _transaction?.Dispose();
            _connection?.Dispose();
        }

        
    }
}
