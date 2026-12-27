using ClickGest.Application.Common;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Cryptography;
using System.Text;

namespace ClickGest.Infrastructure.Security
{
    public sealed class JwtTokenService : ITokenService
    {
        private readonly JwtOptions _options;
        private readonly TimeProvider _timeProvider;
        private readonly SymmetricSecurityKey _signingKey;
        private readonly JsonWebTokenHandler _handler = new();

        public JwtTokenService(IOptions<JwtOptions> options, TimeProvider timeProvider)
        {
            _options = options.Value;
            _timeProvider = timeProvider;
            _signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        }

        public AccessToken CreateAccessToken(
            Guid sessionId,
            Guid userId,
            string email,
            string fullName,
            Guid tenantId,
            Guid roleId,
            string roleName)
        {
            return CreateToken(new Dictionary<string, object>
            {
                ["sub"] = userId.ToString(), ["email"] = email, ["name"] = fullName,
                ["tenant_id"] = tenantId.ToString(), ["role_id"] = roleId.ToString(),
                ["role"] = roleName, ["jti"] = sessionId.ToString()
            });
        }

        public AccessToken CreatePlatformAccessToken(Guid sessionId, Guid userId, string email, string fullName) =>
            CreateToken(new Dictionary<string, object>
            {
                ["sub"] = userId.ToString(), ["email"] = email, ["name"] = fullName,
                ["session_scope"] = "platform", ["jti"] = sessionId.ToString()
            });

        private AccessToken CreateToken(Dictionary<string, object> claims)
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            DateTimeOffset expiresAt = now.AddMinutes(_options.AccessTokenMinutes);

            var descriptor = new SecurityTokenDescriptor
            {
                Issuer = _options.Issuer,
                Audience = _options.Audience,
                IssuedAt = now.UtcDateTime,
                NotBefore = now.UtcDateTime,
                Expires = expiresAt.UtcDateTime,
                SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.HmacSha256),
                Claims = claims
            };

            string token = _handler.CreateToken(descriptor);
            return new AccessToken(token, expiresAt);
        }

        public RefreshTokenSecret CreateRefreshToken(DateTimeOffset now)
        {
            string value = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
            return new RefreshTokenSecret(
                value,
                HashRefreshToken(value),
                now.AddDays(_options.RefreshTokenDays));
        }

        public string HashRefreshToken(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
