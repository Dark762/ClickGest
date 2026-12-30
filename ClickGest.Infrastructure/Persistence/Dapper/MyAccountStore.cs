using ClickGest.Application.Features.Accounts;
using ClickGest.Domain.Subscriptions;
using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Common;
using Dapper;
using System.Text.Json;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class MyAccountStore(IDbConnectionFactory factory, IUnitOfWork uow, IPasswordHasher passwords) : IMyAccountStore
{
    public async Task<bool> UpdateNameAsync(Guid userId, string name)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        if (await c.ExecuteAsync("UPDATE Security.users SET full_name=@name WHERE id=@userId AND is_active", new { name, userId }, tx) != 1) return false;
        await c.ExecuteAsync("INSERT INTO Security.account_events(user_id,action) VALUES(@userId,'profile_updated')", new { userId }, tx);
        tx.Commit(); return true;
    }
    public async Task<bool> ChangePasswordAsync(Guid userId, ChangeMyPassword request)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var hash = await c.ExecuteScalarAsync<string?>("SELECT password_hash FROM Security.users WHERE id=@userId AND is_active FOR UPDATE", new { userId }, tx);
        if (hash is null || !passwords.Verify(request.CurrentPassword, hash)) return false;
        await c.ExecuteAsync("""
            UPDATE Security.users SET password_hash=@hash WHERE id=@userId;
            UPDATE Security.user_sessions SET revoked_at=now() WHERE user_id=@userId AND revoked_at IS NULL;
            UPDATE Security.account_tokens SET used_at=now() WHERE user_id=@userId AND used_at IS NULL;
            DELETE FROM Security.onboarding_sessions WHERE user_id=@userId;
            INSERT INTO Security.account_events(user_id,action) VALUES(@userId,'password_changed');
            """, new { userId, hash = passwords.Hash(request.NewPassword) }, tx);
        tx.Commit(); return true;
    }
    public async Task<MySession[]> GetSessionsAsync(Guid userId, Guid current)
    {
        using var c = await factory.CreateConnectionAsync();
        return (await c.QueryAsync<MySession>("""
            SELECT COALESCE(session_family_id,id) AS Id,created_at AS CreatedAt,refresh_token_expires_at AS ExpiresAt,(id=@current) AS Current,
                client_platform AS ClientPlatform,client_os AS ClientOs,client_browser AS ClientBrowser,session_started_at AS StartedAt
            FROM Security.user_sessions WHERE user_id=@userId AND revoked_at IS NULL AND refresh_token_expires_at>now()
            ORDER BY (id=@current) DESC, created_at DESC
            """, new { userId, current })).ToArray();
    }
    public async Task<bool> RevokeSessionAsync(Guid userId, Guid id)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        await c.ExecuteAsync(SessionLock, new { userId }, tx);
        if (await c.ExecuteAsync("UPDATE Security.user_sessions SET revoked_at=now(),closed_by_user=true WHERE COALESCE(session_family_id,id)=@id AND user_id=@userId AND revoked_at IS NULL", new { id, userId }, tx) == 0) return false;
        await c.ExecuteAsync("INSERT INTO Security.account_events(user_id,action) VALUES(@userId,'session_revoked')", new { userId }, tx);
        tx.Commit(); return true;
    }
    private const string SessionLock = "SELECT pg_advisory_xact_lock(hashtextextended(CAST(@userId AS text), 1415))";
    public async Task<int> RevokeOtherSessionsAsync(Guid userId, Guid current)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        await c.ExecuteAsync(SessionLock,new {userId},tx);
        var family=await c.QuerySingleOrDefaultAsync<Guid?>("SELECT COALESCE(session_family_id,id) FROM Security.user_sessions WHERE id=@current AND user_id=@userId",new {userId,current},tx);
        if(family is null) return 0;
        var count=await c.ExecuteAsync("""
            UPDATE Security.user_sessions SET revoked_at=now(),closed_by_user=true
            WHERE user_id=@userId AND COALESCE(session_family_id,id)<>@family AND revoked_at IS NULL
            """,new {userId,family},tx);
        if(count>0) await c.ExecuteAsync("INSERT INTO Security.account_events(user_id,action) VALUES(@userId,'other_sessions_revoked')",new {userId},tx);
        tx.Commit();return count;
    }
    private const string CompanyAccess = """
        SELECT t.id AS Id,t.commercial_name AS Name,t.legal_name AS LegalName,t.address AS Address,
        t.postal_code AS PostalCode,t.tax_id AS DocumentNumber,t.country_id AS CountryId,t.document_type_id AS DocumentTypeId
        FROM Management.tenants t JOIN Security.tenant_users m ON m.tenant_id=t.id AND m.user_id=@userId
        JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=t.id AND r.is_active AND (r.name='Owner' OR r.template_code='administrator')
        JOIN Security.users u ON u.id=m.user_id AND u.is_active
        JOIN Management.customers c ON c.id=t.customer_id AND c.is_active
        WHERE t.id=@tenantId AND t.is_subscription_active
          AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
        """;
    public async Task<CompanyDetails?> GetCompanyAsync(Guid userId,Guid tenantId)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.QuerySingleOrDefaultAsync<CompanyDetails>(CompanyAccess,new { userId,tenantId });
    }
    public async Task<bool> UpdateCompanyAsync(Guid userId,Guid tenantId,CompanyDetailsUpdate request)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        // Lock the subscription customer first, then the tenant, consistently with catalog writes.
        if(await c.QuerySingleOrDefaultAsync<CompanyDetails>(CompanyAccess+" FOR UPDATE OF c",new {userId,tenantId},tx) is null)return false;
        var before=await c.QuerySingleOrDefaultAsync<CompanyDetails>(CompanyAccess+" FOR UPDATE OF t",new {userId,tenantId},tx);
        if(before is null)return false;
        await c.ExecuteAsync("""
            UPDATE Management.tenants SET commercial_name=@Name, legal_name=@LegalName,address=@Address,postal_code=@PostalCode,updated_at=now()
            WHERE id=@tenantId
            """,new {tenantId,request.Name,request.LegalName,request.Address,request.PostalCode},tx);
        await uow.AuditLogs.SaveAsync(AuditLog.Create(tenantId,userId,AuditActions.Update,"Tenant",tenantId,
            JsonSerializer.Serialize(new {before.Name,before.LegalName,before.Address,before.PostalCode}),
            JsonSerializer.Serialize(request)),tx);
        tx.Commit();return true;
    }
    public async Task<MyCompany[]> GetCompaniesAsync(Guid userId)
    {
        using var c=await factory.CreateConnectionAsync();
        // Memberships, not role names, determine the list. Only the contractual holder
        // receives the billing account identifier, name and quota for that account.
        return (await c.QueryAsync<MyCompany>("""
            SELECT t.id AS Id,t.commercial_name AS Name,COALESCE(r.name,'') AS Role,
              COALESCE(r.is_active AND t.is_subscription_active AND c.is_active AND
                ((c.status_id='trialing' AND c.trial_end_date>now()) OR
                 (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now()))),false) AS Available,
              t.country_id AS CountryId,
              CASE WHEN c.billing_user_id=@userId THEN c.id END AS BillingAccountId,
              CASE WHEN c.billing_user_id=@userId THEN p.name END AS PlanName,
              CASE WHEN c.billing_user_id=@userId AND p.is_active THEN p.max_tenants END AS MaxTenants,
              CASE WHEN c.billing_user_id=@userId THEN (SELECT count(*)::int FROM Management.tenants x WHERE x.customer_id=c.id) END AS UsedTenants
            FROM Security.tenant_users m
            JOIN Security.users u ON u.id=m.user_id AND u.is_active
            JOIN Management.tenants t ON t.id=m.tenant_id
            JOIN Management.customers c ON c.id=t.customer_id
            LEFT JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=m.tenant_id
            LEFT JOIN Management.subscription_plans p ON p.id=c.plan_id AND c.billing_user_id=@userId
            WHERE m.user_id=@userId
            ORDER BY t.commercial_name,t.id
            """,new {userId})).ToArray();
    }
    private sealed record Capacity(Guid Id, int? MaxTenants, int? MaxUsers);
    public async Task<CompanyCreation> CreateCompanyAsync(Guid userId, Guid currentTenant, BusinessSetup request)
    {
        await uow.BeginTransactionAsync();
        try
        {
            var tx = uow.Transaction!; var c = tx.Connection!;
            // Serialize with platform changes/downgrades and invitation capacity checks on the customer.
            var scope = await c.QuerySingleOrDefaultAsync<Capacity>("""
                SELECT c.id AS Id,p.max_tenants AS MaxTenants,p.max_users AS MaxUsers
                FROM Management.customers c JOIN Management.tenants t ON t.customer_id=c.id
                JOIN Management.subscription_plans p ON p.id=c.plan_id
                JOIN Security.tenant_users m ON m.tenant_id=t.id AND m.user_id=@userId
                JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=t.id AND r.is_active
                JOIN Security.users u ON u.id=m.user_id AND u.is_active AND u.email_verified_at IS NOT NULL
                WHERE t.id=@currentTenant AND c.billing_user_id=@userId AND c.is_active AND t.is_subscription_active AND p.is_active
                AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
                FOR UPDATE OF c
                """, new { userId, currentTenant }, tx);
            if (scope is null) { await uow.RollbackAsync(); return new(null,"forbidden"); }
            var count = await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.tenants WHERE customer_id=@Id", new { scope.Id }, tx);
            if (!new PlanCapacity(scope.MaxTenants).HasLegacySeat(count))
            { await uow.RollbackAsync(); return new(null,"tenant_capacity_reached"); }
            if (!await c.ExecuteScalarAsync<bool>("""
                SELECT EXISTS(SELECT 1 FROM Management.countries WHERE id=@CountryId)
                AND EXISTS(SELECT 1 FROM Management.document_types WHERE id=@DocumentTypeId AND (country_id IS NULL OR country_id=@CountryId))
                """, request, tx)) { await uow.RollbackAsync(); return new(null,"invalid_catalog"); }
            var taxId = request.DocumentNumber.Trim().ToUpperInvariant();
            if (await c.ExecuteScalarAsync<bool>("""
                SELECT EXISTS(SELECT 1 FROM Management.tenants WHERE customer_id=@Id AND country_id=@CountryId
                AND document_type_id=@DocumentTypeId AND upper(btrim(tax_id))=@taxId)
                """, new { scope.Id, request.CountryId, request.DocumentTypeId, taxId }, tx))
            { await uow.RollbackAsync(); return new(null,"company_already_exists"); }
            var tenant = Tenant.Create(scope.Id, request.Name, request.CountryId, taxId, request.LegalName, request.DocumentTypeId);
            var id = await uow.Tenants.AddAsync(tenant, tx);
            var owner = Role.Create(id, RoleNames.Owner, "Propietario de la empresa");
            var roleId = await uow.Roles.AddAsync(owner, tx);
            await uow.Roles.GrantOwnerPermissionsAsync(id, roleId, tx);
            await uow.TenantUsers.AddAsync(new TenantUser { TenantId=id, UserId=userId, RoleId=roleId, JoinedAt=DateTimeOffset.UtcNow }, tx);
            await uow.AuditLogs.SaveAsync(AuditLog.Create(id,userId,AuditActions.Create,"Tenant",id,null,
                JsonSerializer.Serialize(new { tenant.Id, tenant.CustomerId, tenant.CommercialName, tenant.CountryId })),tx);
            await uow.AuditLogs.SaveAsync(AuditLog.Create(id,userId,AuditActions.Create,"Role",roleId,null,
                JsonSerializer.Serialize(new { owner.Id, owner.TenantId, owner.Name })),tx);
            await uow.AuditLogs.SaveAsync(AuditLog.Create(id,userId,AuditActions.Create,"TenantUser",userId,null,
                JsonSerializer.Serialize(new { TenantId=id, UserId=userId, RoleId=roleId })),tx);
            await uow.CommitAsync();
            return new(id,"created");
        }
        catch { await uow.RollbackAsync(); throw; }
    }
}
