using ClickGest.Application.Features.Accounts;
using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Common;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class ProgressiveRegistration(IDbConnectionFactory connections, IUnitOfWork uow, IPasswordHasher passwords,
 IAccountTokenDelivery delivery, ILogger<ProgressiveRegistration> logger) : IProgressiveRegistration
{
    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string Normalize(string email) => email.Trim().ToLowerInvariant();
    private sealed record Attempt(string? PasswordHash);
    private sealed record LimitedUser(Guid Id, string Email, string FullName);
    private sealed record Credential(string PasswordHash);
    public async Task RequestAsync(string email, string password)
    {
        if (!delivery.IsConfigured) return;
        email = Normalize(email); var hash = passwords.Hash(password); var token = NewToken(); bool existing;
        using (var c = await connections.CreateConnectionAsync())
        using (var tx = c.BeginTransaction())
        {
            await c.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@email,0))", new { email }, tx);
            await c.ExecuteAsync("DELETE FROM Security.registration_requests WHERE expires_at<=now() AND email=@email", new { email }, tx);
            if (await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.registration_requests WHERE email=@email AND created_at>now()-interval '15 minutes'", new { email }, tx) >= 3) return;
            existing = await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.users WHERE lower(btrim(email))=@email)", new { email }, tx);
            await c.ExecuteAsync("""
            INSERT INTO Security.registration_requests(token_hash,email,password_hash,expires_at)
            VALUES(@TokenHash,@email,@PasswordHash,now()+interval '30 minutes')
            """, new { TokenHash = Hash(token), email, PasswordHash = existing ? null : hash }, tx);
            tx.Commit();
        }
        try { await delivery.SendAsync(email, existing ? "registration_exists" : "registration", existing ? "" : token); }
        catch { logger.LogWarning("Registration email delivery failed; check mail configuration."); }
    }
    public async Task<bool> VerifyAsync(string email, string password, string token)
    {
        email = Normalize(email);
        using var c = await connections.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var attempt = await c.QuerySingleOrDefaultAsync<Attempt>("""
      SELECT password_hash AS PasswordHash FROM Security.registration_requests
      WHERE token_hash=@TokenHash AND email=@email AND expires_at>now() FOR UPDATE
      """, new { TokenHash = Hash(token), email }, tx);
        if (attempt?.PasswordHash is not { } hash || !passwords.Verify(password, hash)) return false;
        var id = await c.ExecuteScalarAsync<Guid?>("""
      INSERT INTO Security.users(email,password_hash,full_name,email_verified_at)
      VALUES(@email,@hash,'',now()) ON CONFLICT DO NOTHING RETURNING id
      """, new { email, hash }, tx);
        if (id is null) return false;
        // Keep the rate-limit marker, but consume the secret and discard the credential.
        await c.ExecuteAsync("UPDATE Security.registration_requests SET password_hash=NULL WHERE token_hash=@TokenHash", new { TokenHash = Hash(token) }, tx);
        await c.ExecuteAsync("INSERT INTO Security.account_events(user_id,action) VALUES(@Id,'email_verified')", new { Id = id.Value }, tx);
        tx.Commit(); return true;
    }
    public async Task<string?> IssueSessionAsync(Guid userId, string password)
    {
        using var c = await connections.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var user = await c.QuerySingleOrDefaultAsync<Credential>("""
      SELECT password_hash AS PasswordHash FROM Security.users
      WHERE id=@userId AND is_active AND email_verified_at IS NOT NULL FOR UPDATE
      """, new { userId }, tx);
        if (user is null || !passwords.Verify(password, user.PasswordHash) || await HasMembership(c, tx, userId)) return null;
        var token = NewToken();
        await c.ExecuteAsync("DELETE FROM Security.onboarding_sessions WHERE user_id=@userId", new { userId }, tx);
        await c.ExecuteAsync("INSERT INTO Security.onboarding_sessions(token_hash,user_id,expires_at) VALUES(@hash,@userId,now()+interval '30 minutes')", new { hash = Hash(token), userId }, tx);
        tx.Commit(); return token;
    }
    private static Task<bool> HasMembership(IDbConnection c, IDbTransaction tx, Guid userId) =>
       c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.tenant_users WHERE user_id=@userId)", new { userId }, tx);
    private static async Task<LimitedUser?> Resolve(IDbConnection c, IDbTransaction tx, string token)
    {
        // User lock serializes setup, password reset and session issuance.
        var hash = Hash(token);
        var id = await c.ExecuteScalarAsync<Guid?>("SELECT user_id FROM Security.onboarding_sessions WHERE token_hash=@hash AND expires_at>now()", new { hash }, tx);
        if (id is null) return null;
        var user = await c.QuerySingleOrDefaultAsync<LimitedUser>("""
      SELECT id,email,full_name AS FullName FROM Security.users
      WHERE id=@id AND is_active AND email_verified_at IS NOT NULL FOR UPDATE
      """, new { id }, tx);
        if (user is null || await HasMembership(c, tx, user.Id)) return null;
        var valid = await c.ExecuteScalarAsync<string?>("SELECT token_hash FROM Security.onboarding_sessions WHERE token_hash=@hash AND user_id=@id AND expires_at>now() FOR UPDATE", new { hash, id }, tx);
        return valid is null ? null : user;
    }
    public async Task<OnboardingProfile?> GetProfileAsync(string token)
    {
        using var c = await connections.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var user = await Resolve(c, tx, token); tx.Commit(); return user is null ? null : new(user.Email, user.FullName);
    }
    public async Task<bool> SaveProfileAsync(string token, string fullName)
    {
        using var c = await connections.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var user = await Resolve(c, tx, token); if (user is null) return false;
        await c.ExecuteAsync("UPDATE Security.users SET full_name=@fullName WHERE id=@Id", new { fullName, user.Id }, tx);
        tx.Commit(); return true;
    }
    public async Task<RegistrationCatalog> GetCatalogAsync()
    {
        using var c = await connections.CreateConnectionAsync();
        return new((await c.QueryAsync<RegistrationCountry>("SELECT id,name FROM Management.countries ORDER BY name")).ToArray(),
            (await c.QueryAsync<RegistrationDocument>("SELECT id,country_id AS CountryId,description FROM Management.document_types ORDER BY description")).ToArray());
    }
    public async Task RevokeAsync(string token)
    {
        using var c = await connections.CreateConnectionAsync();
        await c.ExecuteAsync("DELETE FROM Security.onboarding_sessions WHERE token_hash=@hash", new { hash = Hash(token) });
    }
    public async Task<BusinessSetupResult> CreateBusinessAsync(string token, BusinessSetup request)
    {
        await uow.BeginTransactionAsync();
        try
        {
            var tx = uow.Transaction!; var c = tx.Connection!;
            var user = await Resolve(c, tx, token);
            if (user is null) { await uow.RollbackAsync(); return BusinessSetupResult.Unauthorized; }
            if (string.IsNullOrWhiteSpace(user.FullName)) { await uow.RollbackAsync(); return BusinessSetupResult.IncompleteProfile; }
            if (!await c.ExecuteScalarAsync<bool>("""
          SELECT EXISTS(SELECT 1 FROM Management.countries WHERE id=@CountryId)
          AND EXISTS(SELECT 1 FROM Management.document_types WHERE id=@DocumentTypeId AND (country_id IS NULL OR country_id=@CountryId))
          """, request, tx)) { await uow.RollbackAsync(); return BusinessSetupResult.InvalidCatalog; }
            var taxId = request.DocumentNumber.Trim().ToUpperInvariant();
            if (await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.customers WHERE upper(btrim(tax_id))=@taxId OR lower(btrim(contact_email))=@Email)", new { taxId, user.Email }, tx))
            { await uow.RollbackAsync(); return BusinessSetupResult.Conflict; }
            var customer = Customer.Create(request.LegalName ?? request.Name, taxId, request.DocumentTypeId, user.Email);
            var customerId = await uow.Customers.AddAsync(customer, tx);
            await c.ExecuteAsync("UPDATE Management.customers SET billing_user_id=@UserId WHERE id=@CustomerId", new { UserId = user.Id, CustomerId = customerId }, tx);
            var tenant = Tenant.Create(customerId, request.Name, request.CountryId, taxId, request.LegalName, request.DocumentTypeId);
            var tenantId = await uow.Tenants.AddAsync(tenant, tx);
            var owner = Role.Create(tenantId, RoleNames.Owner, "Propietario de la empresa");
            var roleId = await uow.Roles.AddAsync(owner, tx);
            await uow.Roles.GrantOwnerPermissionsAsync(tenantId, roleId, tx);
            var membership = new TenantUser { TenantId = tenantId, UserId = user.Id, RoleId = roleId, JoinedAt = DateTimeOffset.UtcNow };
            await uow.TenantUsers.AddAsync(membership, tx);
            async Task Audit(string entity, Guid id, object values)
            {
                await uow.AuditLogs.SaveAsync(AuditLog.Create(tenantId, user.Id, AuditActions.Create, entity, id, null, JsonSerializer.Serialize(values)), tx);
            }
            await Audit("Customer", customerId, new { customer.Id, customer.FullName, customer.TaxId, customer.DocumentTypeId, customer.ContactEmail, customer.PlanId, customer.StatusId, customer.TrialEndDate, customer.IsActive });
            await Audit("Tenant", tenantId, new { tenant.Id, tenant.CustomerId, tenant.CommercialName, tenant.LegalName, tenant.TaxId, tenant.DocumentTypeId, tenant.CountryId });
            await Audit("User", user.Id, new { user.Id, user.Email, user.FullName });
            await Audit("Role", roleId, new { owner.Id, owner.TenantId, owner.Name });
            await Audit("TenantUser", user.Id, new { membership.TenantId, membership.UserId, membership.RoleId, membership.JoinedAt });
            await c.ExecuteAsync("DELETE FROM Security.onboarding_sessions WHERE user_id=@Id", new { user.Id }, tx);
            await uow.CommitAsync(); return BusinessSetupResult.Created;
        }
        catch (PostgresException e) when (e.SqlState == "23505") { await uow.RollbackAsync(); return BusinessSetupResult.Conflict; }
        catch { await uow.RollbackAsync(); throw; }
    }
}
