using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using Dapper;
using System.Data;

namespace ClickGest.Infrastructure.Persistence.Dapper
{
    public sealed class UserSessionRepository : IUserSessionRepository
    {
        private readonly IDbConnectionFactory _connectionFactory;

        public UserSessionRepository(IDbConnectionFactory connectionFactory)
        {
            _connectionFactory = connectionFactory;
        }

        public async Task AddAsync(UserSession session, IDbTransaction? transaction = null)
        {
            const string sql = @"
                INSERT INTO Security.user_sessions (
                    id,
                    user_id,
                    tenant_id,
                    refresh_token_hash,
                    refresh_token_expires_at,
                    created_at,
                    revoked_at,
                    replaced_by_session_id,
                    ip_address,
                    user_agent, session_family_id, session_started_at, client_platform, client_os, client_browser, closed_by_user
                ) VALUES (
                    @Id,
                    @UserId,
                    @TenantId,
                    @RefreshTokenHash,
                    @RefreshTokenExpiresAt,
                    @CreatedAt,
                    @RevokedAt,
                    @ReplacedBySessionId,
                    @IpAddress,
                    @UserAgent, @SessionFamilyId, @SessionStartedAt, @ClientPlatform, @ClientOs, @ClientBrowser, @ClosedByUser
                );";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                await connection.ExecuteAsync(sql, session, transaction);
            }
            finally
            {
                if (transaction is null)
                {
                    connection.Dispose();
                }
            }
        }

        public async Task AuditPlatformSessionAsync(Guid userId, Guid sessionId, string action, IDbTransaction? transaction = null)
        {
            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();
            try
            {
                await connection.ExecuteAsync("""
                    INSERT INTO Security.platform_audit(user_id, session_id, action)
                    VALUES(@userId, @sessionId, @action)
                    """, new { userId, sessionId, action }, transaction);
            }
            finally { if (transaction is null) connection.Dispose(); }
        }

        public async Task<UserSession?> GetByRefreshTokenHashAsync(string refreshTokenHash)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    id AS Id,
                    user_id AS UserId,
                    tenant_id AS TenantId,
                    refresh_token_hash AS RefreshTokenHash,
                    refresh_token_expires_at AS RefreshTokenExpiresAt,
                    created_at AS CreatedAt,
                    revoked_at AS RevokedAt,
                    replaced_by_session_id AS ReplacedBySessionId,
                    ip_address AS IpAddress,
                    user_agent AS UserAgent, session_family_id AS SessionFamilyId,
                    session_started_at AS SessionStartedAt, client_platform AS ClientPlatform,
                    client_os AS ClientOs, client_browser AS ClientBrowser, closed_by_user AS ClosedByUser
                FROM Security.user_sessions
                WHERE refresh_token_hash = @RefreshTokenHash
                LIMIT 1;";

            return await connection.QuerySingleOrDefaultAsync<UserSession>(
                sql,
                new { RefreshTokenHash = refreshTokenHash });
        }

        public async Task<UserSession?> GetActiveByIdAsync(Guid sessionId, Guid userId)
        {
            using var connection = _connectionFactory.CreateConnection();

            const string sql = @"
                SELECT
                    id AS Id,
                    user_id AS UserId,
                    tenant_id AS TenantId,
                    refresh_token_hash AS RefreshTokenHash,
                    refresh_token_expires_at AS RefreshTokenExpiresAt,
                    created_at AS CreatedAt,
                    revoked_at AS RevokedAt,
                    replaced_by_session_id AS ReplacedBySessionId,
                    ip_address AS IpAddress,
                    user_agent AS UserAgent, session_family_id AS SessionFamilyId,
                    session_started_at AS SessionStartedAt, client_platform AS ClientPlatform,
                    client_os AS ClientOs, client_browser AS ClientBrowser, closed_by_user AS ClosedByUser
                FROM Security.user_sessions
                WHERE id = @SessionId
                  AND user_id = @UserId
                  AND revoked_at IS NULL
                  AND refresh_token_expires_at > now()
                  AND EXISTS (SELECT 1 FROM Security.users u WHERE u.id = @UserId AND u.is_active)
                LIMIT 1;";

            return await connection.QuerySingleOrDefaultAsync<UserSession>(
                sql,
                new { SessionId = sessionId, UserId = userId });
        }

        public async Task<bool> TryRevokeAsync(
            Guid sessionId,
            Guid userId,
            DateTimeOffset revokedAt,
            Guid? replacedBySessionId = null,
            IDbTransaction? transaction = null)
        {
            const string sql = @"
                UPDATE Security.user_sessions
                SET revoked_at = @RevokedAt,
                    replaced_by_session_id = COALESCE(@ReplacedBySessionId, replaced_by_session_id)
                WHERE id = @SessionId
                  AND user_id = @UserId
                  AND revoked_at IS NULL;";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                if (transaction is not null && replacedBySessionId.HasValue)
                    await connection.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(CAST(@UserId AS text), 1415))", new { UserId = userId }, transaction);
                int rows = await connection.ExecuteAsync(
                    sql,
                    new { SessionId = sessionId, UserId = userId, RevokedAt = revokedAt, ReplacedBySessionId = replacedBySessionId },
                    transaction);

                return rows > 0;
            }
            finally
            {
                if (transaction is null)
                {
                    connection.Dispose();
                }
            }
        }

        public async Task<int> RevokeAllActiveForUserAsync(
            Guid userId,
            DateTimeOffset revokedAt,
            IDbTransaction? transaction = null)
        {
            const string sql = @"
                UPDATE Security.user_sessions
                SET revoked_at = @RevokedAt
                WHERE user_id = @UserId
                  AND revoked_at IS NULL;";

            var connection = transaction?.Connection ?? await _connectionFactory.CreateConnectionAsync();

            try
            {
                return await connection.ExecuteAsync(
                    sql,
                    new { UserId = userId, RevokedAt = revokedAt },
                    transaction);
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
