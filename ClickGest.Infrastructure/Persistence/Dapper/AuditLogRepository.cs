using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using Dapper;
using System.Data;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public class AuditLogRepository : IAuditLogRepository
    {
        private readonly IDbConnectionFactory _connectionFactory;

        public AuditLogRepository(IDbConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        public async Task SaveAsync(AuditLog log, IDbTransaction? transaction = null)
        {
            const string sql = @"
                                INSERT INTO Security.""audit_logs"" (
                                    id, tenant_id, user_id, action_id, entity_name, 
                                    entity_id, old_values, new_values, created_at
                                ) VALUES (
                                    @Id, @TenantId, @UserId, @ActionId, @EntityName, 
                                    @EntityId, @OldValues::jsonb, @NewValues::jsonb, @CreatedAt
                                )";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                await connection.ExecuteAsync(sql, log, transaction);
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
