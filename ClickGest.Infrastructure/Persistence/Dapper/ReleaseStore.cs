using ClickGest.Application.Features.Distribution;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Distribution;
using Dapper;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class ReleaseStore(IDbConnectionFactory factory) : IReleaseStore
{
    private const string Columns = "platform,channel,version,minimum_version AS MinimumVersion,notes,published_at AS PublishedAt";
    private const string Target = " FROM Management.client_releases WHERE platform=@Platform AND channel=@Channel";
    public async Task<ReleaseInfo?> LatestAsync(string platform, string channel)
    {
        using var c = await factory.CreateConnectionAsync();
        return await c.QuerySingleOrDefaultAsync<ReleaseInfo>("SELECT "+Columns+Target+" ORDER BY version_code DESC LIMIT 1", new { Platform=platform, Channel=channel });
    }

    public async Task<ReleaseOverview> OverviewAsync(string platform, string channel, int offset, int limit)
    {
        using var c = await factory.CreateConnectionAsync();
        var args = new { Platform=platform, Channel=channel, Offset=offset, Limit=limit };
        using var rows = await c.QueryMultipleAsync("SELECT "+Columns+Target+" ORDER BY version_code DESC LIMIT 1; SELECT "+Columns+Target+
            " ORDER BY version_code DESC LIMIT @Limit OFFSET @Offset; SELECT count(*)::int"+Target+"""
            ; SELECT version,count(*)::int AS Users FROM Management.client_version_observations
            WHERE platform=@Platform AND channel=@Channel AND observed_at >= now()-interval '30 days'
            GROUP BY version ORDER BY count(*) DESC,version LIMIT 100
            """, args);
        var latest = await rows.ReadSingleOrDefaultAsync<ReleaseInfo>();
        var history = (await rows.ReadAsync<ReleaseInfo>()).ToArray();
        var total = await rows.ReadSingleAsync<int>();
        var usage = (await rows.ReadAsync<VersionUsage>()).ToArray();
        return new(latest,history,total,usage);
    }

    public async Task<bool> PublishAsync(PublishRelease request, Guid actor, Guid session)
    {
        if (!ReleasePolicy.ValidPublication(request)) return false;
        using var c = await factory.CreateConnectionAsync();
        using var tx = c.BeginTransaction();
        // Lock operator row and serialize all publications (rare global writes).
        if (await c.ExecuteScalarAsync<Guid?>("SELECT user_id FROM Security.platform_admins WHERE user_id=@Actor FOR KEY SHARE", new { Actor=actor },tx) is null) return false;
        await c.ExecuteAsync("LOCK TABLE Management.client_releases IN SHARE ROW EXCLUSIVE MODE",transaction:tx);
        var args = new { request.Platform,request.Channel,request.Version,request.MinimumVersion,Notes=request.Notes.Trim(),Actor=actor,
            VersionCode=ReleasePolicy.Code(request.Version)!.Value, MinimumCode=ReleasePolicy.Code(request.MinimumVersion)!.Value };
        var latest = await c.ExecuteScalarAsync<long?>("SELECT max(version_code)"+Target,args,tx);
        if (latest >= args.VersionCode) return false;
        await c.ExecuteAsync("""
            INSERT INTO Management.client_releases(platform,channel,version,version_code,minimum_version,minimum_code,notes,published_by)
            VALUES(@Platform,@Channel,@Version,@VersionCode,@MinimumVersion,@MinimumCode,@Notes,@Actor)
            """,args,tx);
        await c.ExecuteAsync("INSERT INTO Security.platform_audit(user_id,session_id,action) VALUES(@Actor,@Session,'client-release-published')",new { Actor=actor,Session=session },tx);
        tx.Commit();
        return true;
    }

    public async Task ObserveAsync(ClientVersionReport report, Guid actor)
    {
        using var c = await factory.CreateConnectionAsync();
        await c.ExecuteAsync("""
            INSERT INTO Management.client_version_observations(user_id,platform,channel,version)
            VALUES(@Actor,@Platform,@Channel,@Version)
            ON CONFLICT(user_id,platform,channel) DO UPDATE SET version=EXCLUDED.version,observed_at=now()
            WHERE Management.client_version_observations.version<>EXCLUDED.version OR
                  Management.client_version_observations.observed_at < now()-interval '5 minutes'
            """, new { Actor=actor,report.Platform,report.Channel,report.Version });
    }
}
