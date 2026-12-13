using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Domain.ReadModels;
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

        public async Task GrantOwnerPermissionsAsync(Guid tenantId, Guid roleId, IDbTransaction? transaction = null)
        {
            const string sql = """
                INSERT INTO Security.role_permissions(role_id, permission_id)
                SELECT r.id, p.id FROM Security.roles r CROSS JOIN Security.permissions p
                WHERE r.id=@RoleId AND r.tenant_id=@TenantId AND r.name='Owner'
                  AND p.code = ANY(@Codes) AND p.is_active
                ON CONFLICT DO NOTHING
                """;
            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();
            try { await connection.ExecuteAsync(sql, new { TenantId = tenantId, RoleId = roleId, Codes = ClickGest.Domain.Constants.PermissionCodes.All.ToArray() }, transaction); }
            finally { if (transaction is null) connection.Dispose(); }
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

        public async Task<RoleSummary?> GetByIdAsync(Guid roleId, Guid tenantId)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    id AS Id,
                    tenant_id AS TenantId,
                    name AS Name,
                    description AS Description,
                    is_active AS IsActive
                FROM Security.roles
                WHERE id = @RoleId
                  AND tenant_id = @TenantId
                LIMIT 1;";

            return await connection.QuerySingleOrDefaultAsync<RoleSummary>(
                sql,
                new { RoleId = roleId, TenantId = tenantId });
        }

        public async Task<RoleSummary?> GetByNameAsync(Guid tenantId, string name)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    id AS Id,
                    tenant_id AS TenantId,
                    name AS Name,
                    description AS Description,
                    is_active AS IsActive
                FROM Security.roles
                WHERE tenant_id = @TenantId
                  AND name = @Name
                LIMIT 1;";

            return await connection.QuerySingleOrDefaultAsync<RoleSummary>(
                sql,
                new { TenantId = tenantId, Name = name });
        }

        public async Task<IReadOnlyList<RoleSummary>> GetAllForTenantAsync(Guid tenantId)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    id AS Id,
                    tenant_id AS TenantId,
                    name AS Name,
                    description AS Description,
                    is_active AS IsActive
                FROM Security.roles
                WHERE tenant_id = @TenantId
                ORDER BY name;";

            var rows = await connection.QueryAsync<RoleSummary>(sql, new { TenantId = tenantId });
            return rows.ToList();
        }

        public async Task<IReadOnlyList<string>> GetPermissionCodesAsync(Guid tenantId, Guid roleId)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT p.code
                FROM Security.role_permissions rp
                INNER JOIN Security.roles r ON r.id = rp.role_id
                INNER JOIN Security.permissions p ON p.id = rp.permission_id
                WHERE rp.role_id = @RoleId
                  AND r.tenant_id = @TenantId
                  AND r.is_active = true
                  AND p.is_active = true
                ORDER BY p.code;";

            var rows = await connection.QueryAsync<string>(
                sql,
                new { TenantId = tenantId, RoleId = roleId });

            return rows.ToList();
        }
    }
}
