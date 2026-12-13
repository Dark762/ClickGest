using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using Dapper;
using System.Data;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public class TenantUserRepository : ITenantUserRepository
    {
        private readonly IDbConnectionFactory _connectionFactory;

        public TenantUserRepository(IDbConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        public async Task AddAsync(TenantUser entity, IDbTransaction? transaction = null)
        {
            const string sql = @"
                INSERT INTO Security.tenant_users (
                    tenant_id, user_id, role_id, joined_at
                ) VALUES (
                    @TenantId, @UserId, @RoleId, @JoinedAt
                );";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                await connection.ExecuteAsync(sql, entity, transaction);
            }
            finally
            {
                if (transaction is null)
                {
                    connection.Dispose();
                }
            }
        }
    }
}
