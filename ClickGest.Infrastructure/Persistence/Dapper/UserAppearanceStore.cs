using ClickGest.Application.Features.Preferences;
using ClickGest.Shared.Abstractions;
using Dapper;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class UserAppearanceStore(IDbConnectionFactory connections) : IUserAppearanceStore
{
    public async Task<string?> GetAsync(Guid? tenantId, Guid userId, string platform)
    {
        using var connection = await connections.CreateConnectionAsync();
        return await connection.QuerySingleOrDefaultAsync<string>(
            tenantId.HasValue
                ? "SELECT mode FROM Security.user_appearance WHERE tenant_id=@tenantId AND user_id=@userId AND platform=@platform"
                : "SELECT mode FROM Security.platform_user_appearance WHERE user_id=@userId AND platform=@platform",
            new { tenantId, userId, platform });
    }

    public async Task SaveAsync(Guid? tenantId, Guid userId, string platform, string mode)
    {
        using var connection = await connections.CreateConnectionAsync();
        await connection.ExecuteAsync(tenantId.HasValue ? """
            INSERT INTO Security.user_appearance (tenant_id,user_id,platform,mode)
            VALUES (@tenantId,@userId,@platform,@mode)
            ON CONFLICT (tenant_id,user_id,platform)
            DO UPDATE SET mode=EXCLUDED.mode,updated_at=now()
            """ : """
            INSERT INTO Security.platform_user_appearance (user_id,platform,mode)
            VALUES (@userId,@platform,@mode)
            ON CONFLICT (user_id,platform)
            DO UPDATE SET mode=EXCLUDED.mode,updated_at=now()
            """, new { tenantId, userId, platform, mode });
    }
}
