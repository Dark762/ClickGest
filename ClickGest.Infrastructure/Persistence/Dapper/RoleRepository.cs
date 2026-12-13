using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using Dapper;
using System.Data;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public class RoleRepository : IRoleRepository
    {
        private readonly IDbConnectionFactory _connectionFactory;

        public RoleRepository(IDbConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        public async Task<Guid> AddAsync(Role role, IDbTransaction? transaction = null)
        {
            const string sql = @"
                INSERT INTO Security.roles (
                    id, tenant_id, name, description, is_active, created_at
                ) VALUES (
                    @Id, @TenantId, @Name, @Description, @IsActive, @CreatedAt
                ) RETURNING id;";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                return await connection.QuerySingleAsync<Guid>(sql, role, transaction);
            }
            finally
            {
                if (transaction is null)
                {
                    connection.Dispose();
                }
            }
        }

        public async Task<bool> ExistsByNameAsync(Guid tenantId, string name)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT EXISTS (
                    SELECT 1 FROM Security.roles
                    WHERE tenant_id = @TenantId AND name = @Name
                );";

            return await connection.ExecuteScalarAsync<bool>(sql, new { TenantId = tenantId, Name = name });
        }
    }
}
