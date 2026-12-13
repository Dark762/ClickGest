using Microsoft.Extensions.Configuration;
using System.Text;

namespace ClickGest.Infrastructure.Security
{
    public sealed class JwtOptions
    {
        public const string SectionName = "Authentication:Jwt";
        public const string Placeholder = "CHANGE_ME";

        public string Issuer { get; set; } = "ClickGest";
        public string Audience { get; set; } = "ClickGest";
        public string SigningKey { get; set; } = string.Empty;
        public int AccessTokenMinutes { get; set; } = 15;
        public int RefreshTokenDays { get; set; } = 7;

        public bool IsValid(out string? error)
        {
            if (string.IsNullOrWhiteSpace(Issuer))
            {
                error = "Authentication:Jwt:Issuer es obligatorio.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(Audience))
            {
                error = "Authentication:Jwt:Audience es obligatorio.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(SigningKey) ||
                SigningKey.StartsWith(Placeholder, StringComparison.Ordinal))
            {
                error = "Authentication:Jwt:SigningKey no esta configurada. " +
                        "Usa User Secrets o una variable de entorno con al menos 32 bytes.";
                return false;
            }

            if (Encoding.UTF8.GetByteCount(SigningKey) < 32)
            {
                error = "Authentication:Jwt:SigningKey debe tener al menos 32 bytes.";
                return false;
            }

            if (AccessTokenMinutes is < 1 or > 120)
            {
                error = "Authentication:Jwt:AccessTokenMinutes debe estar entre 1 y 120.";
                return false;
            }

            if (RefreshTokenDays is < 1 or > 90)
            {
                error = "Authentication:Jwt:RefreshTokenDays debe estar entre 1 y 90.";
                return false;
            }

            error = null;
            return true;
        }

        public static JwtOptions FromConfiguration(IConfiguration configuration)
        {
            var options = configuration.GetSection(SectionName).Get<JwtOptions>() ?? new JwtOptions();

            if (!options.IsValid(out string? error))
            {
                throw new InvalidOperationException(error);
            }

            return options;
        }
    }
}
