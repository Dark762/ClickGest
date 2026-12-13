using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Domain.ReadModels;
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

        public async Task<IReadOnlyList<TenantMembership>> GetMembershipsByUserIdAsync(Guid userId)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    tu.tenant_id AS TenantId,
                    t.commercial_name AS TenantName,
                    tu.role_id AS RoleId,
                    r.name AS RoleName,
                    COALESCE(r.is_active, false) AS IsRoleActive,
                    (t.is_subscription_active AND c.is_active AND ((c.status_id = 'trialing' AND c.trial_end_date > now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date > now())))) AS IsTenantActive
                FROM Security.tenant_users tu
                INNER JOIN Management.tenants t ON t.id = tu.tenant_id
                INNER JOIN Management.customers c ON c.id = t.customer_id
                LEFT JOIN Security.roles r
                    ON r.id = tu.role_id
                   AND r.tenant_id = tu.tenant_id
                WHERE tu.user_id = @UserId
                ORDER BY t.commercial_name;";

            var rows = await connection.QueryAsync<TenantMembership>(sql, new { UserId = userId });
            return rows.ToList();
        }

        public async Task<TenantMembership?> GetMembershipAsync(Guid userId, Guid tenantId)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    tu.tenant_id AS TenantId,
                    t.commercial_name AS TenantName,
                    tu.role_id AS RoleId,
                    r.name AS RoleName,
                    COALESCE(r.is_active, false) AS IsRoleActive,
                    (t.is_subscription_active AND c.is_active AND ((c.status_id = 'trialing' AND c.trial_end_date > now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date > now())))) AS IsTenantActive
                FROM Security.tenant_users tu
                INNER JOIN Management.tenants t ON t.id = tu.tenant_id
                INNER JOIN Management.customers c ON c.id = t.customer_id
                LEFT JOIN Security.roles r
                    ON r.id = tu.role_id
                   AND r.tenant_id = tu.tenant_id
                WHERE tu.user_id = @UserId
                  AND tu.tenant_id = @TenantId
                LIMIT 1;";

            return await connection.QuerySingleOrDefaultAsync<TenantMembership>(
                sql,
                new { UserId = userId, TenantId = tenantId });
        }
    }
}
