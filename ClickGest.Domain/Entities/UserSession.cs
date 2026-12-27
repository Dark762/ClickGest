namespace ClickGest.Domain.Entities
{
    /// <summary>
    /// Server-side session used for refresh-token rotation and revocation. Only the
    /// SHA-256 hash of the refresh token is persisted; the raw token never reaches the
    /// database.
    /// </summary>
    public sealed class UserSession
    {
        public Guid Id { get; set; }
        public Guid UserId { get; set; }
        public Guid? TenantId { get; set; }
        public string RefreshTokenHash { get; set; } = string.Empty;
        public DateTimeOffset RefreshTokenExpiresAt { get; set; }
        public DateTimeOffset CreatedAt { get; set; }
        public DateTimeOffset? RevokedAt { get; set; }
        public Guid? ReplacedBySessionId { get; set; }
        public string? IpAddress { get; set; }
        public string? UserAgent { get; set; }
        public Guid? SessionFamilyId { get; set; }
        public DateTimeOffset? SessionStartedAt { get; set; }
        public string? ClientPlatform { get; set; }
        public string? ClientOs { get; set; }
        public string? ClientBrowser { get; set; }
        public bool ClosedByUser { get; set; }
    }
}
