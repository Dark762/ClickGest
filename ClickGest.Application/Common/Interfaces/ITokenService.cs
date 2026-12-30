namespace ClickGest.Application.Common
{
    public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt);

    public sealed record RefreshTokenSecret(string Value, string Hash, DateTimeOffset ExpiresAt);

    public interface ITokenService
    {
        AccessToken CreateAccessToken(
            Guid sessionId,
            Guid userId,
            string email,
            string fullName,
            Guid tenantId,
            Guid roleId,
            string roleName);

        AccessToken CreatePlatformAccessToken(Guid sessionId, Guid userId, string email, string fullName);

        RefreshTokenSecret CreateRefreshToken(DateTimeOffset now);

        string HashRefreshToken(string token);
    }
}
