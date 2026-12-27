using ClickGest.Domain.Entities;
using System.Data;

namespace ClickGest.Domain.Interfaces
{
    public interface IUserSessionRepository
    {
        Task AddAsync(UserSession session, IDbTransaction? transaction = null);

        Task AuditPlatformSessionAsync(Guid userId, Guid sessionId, string action, IDbTransaction? transaction = null);

        Task<UserSession?> GetByRefreshTokenHashAsync(string refreshTokenHash);

        Task<UserSession?> GetActiveByIdAsync(Guid sessionId, Guid userId);

        /// <summary>
        /// Atomically revokes a session only when it is still active. Returns
        /// <c>false</c> when another request already rotated or revoked it.
        /// </summary>
        Task<bool> TryRevokeAsync(
            Guid sessionId,
            Guid userId,
            DateTimeOffset revokedAt,
            Guid? replacedBySessionId = null,
            IDbTransaction? transaction = null);

        Task<int> RevokeAllActiveForUserAsync(
            Guid userId,
            DateTimeOffset revokedAt,
            IDbTransaction? transaction = null);
    }
}
