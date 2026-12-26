using ClickGest.Application.Features.Accounts;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Common;
using Dapper;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class AccountRecovery(IDbConnectionFactory factory, IPasswordHasher hasher, IAccountTokenDelivery delivery, ILogger<AccountRecovery> logger) : IAccountRecovery
{
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private sealed record AccountRow(Guid Id, string Email);
    private sealed record TokenRow(Guid Id, Guid UserId);
    public async Task RequestAsync(string email, string purpose)
    {
        if (!delivery.IsConfigured) return;
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var account = await c.QuerySingleOrDefaultAsync<AccountRow>("SELECT id,email FROM Security.users WHERE lower(btrim(email))=@Email AND is_active FOR UPDATE",
            new { Email = email.Trim().ToLowerInvariant() }, tx);
        if (account is null) return;
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await c.ExecuteAsync("UPDATE Security.account_tokens SET used_at=now() WHERE user_id=@Id AND purpose=@Purpose AND used_at IS NULL",
            new { account.Id, Purpose = purpose }, tx);
        await c.ExecuteAsync("INSERT INTO Security.account_tokens(user_id,purpose,token_hash,expires_at) VALUES(@Id,@Purpose,@Hash,now()+interval '30 minutes')",
            new { account.Id, Purpose = purpose, Hash = Hash(token) }, tx); tx.Commit();
        try { await delivery.SendAsync(account.Email, purpose, token); }
        catch { logger.LogWarning("Account email delivery failed; check mail configuration."); }
    }
    public async Task<bool> RedeemAsync(string token, string purpose, string? newPassword = null)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        // Lock user first, same order as RequestAsync. Avoid two concurrent resets on a single identity.
        var userId = await c.ExecuteScalarAsync<Guid?>("SELECT user_id FROM Security.account_tokens WHERE token_hash=@Hash AND purpose=@Purpose", new { Hash = Hash(token), Purpose = purpose }, tx);
        if (userId is null) return false;
        var active = await c.ExecuteScalarAsync<bool?>("SELECT is_active FROM Security.users WHERE id=@Id FOR UPDATE", new { Id = userId.Value }, tx);
        if (active != true) return false;
        var row = await c.QuerySingleOrDefaultAsync<TokenRow>("""
            UPDATE Security.account_tokens SET used_at=now()
            WHERE token_hash=@Hash AND purpose=@Purpose AND used_at IS NULL AND expires_at>now()
            RETURNING id AS Id,user_id AS UserId
            """, new { Hash = Hash(token), Purpose = purpose }, tx);
        if (row is null) return false;
        if (purpose == "verify")
            await c.ExecuteAsync("UPDATE Security.users SET email_verified_at=COALESCE(email_verified_at,now()) WHERE id=@UserId", new { row.UserId }, tx);
        else if (purpose == "reset" && newPassword is not null)
        {
            await c.ExecuteAsync("UPDATE Security.users SET password_hash=@Hash WHERE id=@UserId", new { row.UserId, Hash = hasher.Hash(newPassword) }, tx);
            await c.ExecuteAsync("UPDATE Security.user_sessions SET revoked_at=now() WHERE user_id=@UserId AND revoked_at IS NULL", new { row.UserId }, tx);
            await c.ExecuteAsync("DELETE FROM Security.onboarding_sessions WHERE user_id=@UserId", new { row.UserId }, tx);
        }
        else return false;
        await c.ExecuteAsync("INSERT INTO Security.account_events(user_id,action) VALUES(@UserId,@Action)", new { row.UserId, Action = purpose == "verify" ? "email_verified" : "credential_reset" }, tx);
        tx.Commit(); return true;
    }
}
