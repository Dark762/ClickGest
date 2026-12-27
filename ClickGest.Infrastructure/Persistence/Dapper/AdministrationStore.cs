using ClickGest.Application.Features.Administration;
using ClickGest.Domain.Constants;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Common;
using Dapper;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClickGest.Infrastructure.Persistence.Dapper;

/// <summary>Every tenant write is bound to the authenticated tenant. Platform writes
/// have a distinct, explicitly provisioned operator and audit trail.</summary>
public sealed class AdministrationStore(IDbConnectionFactory factory, IPasswordHasher passwords) : IAdministrationStore
{
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private const string OwnerCheck = """
        SELECT EXISTS(SELECT 1 FROM Security.tenant_users tu JOIN Security.roles r
        ON r.id=tu.role_id AND r.tenant_id=tu.tenant_id JOIN Security.users u ON u.id=tu.user_id
        WHERE tu.tenant_id=@TenantId AND tu.user_id=@Actor AND r.name='Owner' AND r.is_active AND u.is_active)
        """;
    private static async Task Audit(IDbConnection c, IDbTransaction tx, Guid tenantId, Guid actor, string action, string entity, Guid id) =>
        await c.ExecuteAsync("""
            INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id)
            VALUES(@TenantId,@Actor,@Action,@Entity,@Id)
            """, new { TenantId = tenantId, Actor = actor, Action = action, Entity = entity, Id = id }, tx);

    private const string BillingHolder = """
        SELECT c.id FROM Management.customers c JOIN Management.tenants t ON t.customer_id=c.id
        JOIN Security.tenant_users tu ON tu.tenant_id=t.id AND tu.user_id=@Actor
        JOIN Security.roles r ON r.id=tu.role_id AND r.tenant_id=t.id
        JOIN Security.users u ON u.id=tu.user_id
        WHERE t.id=@TenantId AND c.billing_user_id=@Actor AND c.is_active AND u.is_active
          AND u.email_verified_at IS NOT NULL AND r.name='Owner' AND r.is_active
        """;
    private const string BillingRequests = """
        SELECT q.id AS Id,q.target_plan_id AS TargetPlanId,q.status AS Status,q.monthly_price AS MonthlyPrice,
        q.created_at AS CreatedAt,q.resolved_at AS ResolvedAt,q.customer_id AS CustomerId,c.full_name AS CustomerName,
        q.from_plan_id AS FromPlanId
        FROM Management.subscription_change_requests q JOIN Management.customers c ON c.id=q.customer_id
        """;
    public async Task<bool> IsBillingHolderAsync(Guid tenantId, Guid userId, bool restricted = false)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.ExecuteScalarAsync<Guid?>(BillingHolder + (restricted ?
            " AND c.status_id IN ('trialing','active','past_due','unpaid') AND t.is_subscription_active" : ""),
            new { TenantId=tenantId, Actor=userId }) is not null;
    }
    private sealed record BillingCurrent(string? PlanId, string? Status, DateTime? EndDate);
    public async Task<BillingOverview?> GetBillingAsync(Guid tenantId, Guid actor)
    {
        using var c=await factory.CreateConnectionAsync();
        var id=await c.ExecuteScalarAsync<Guid?>(BillingHolder,new { TenantId=tenantId, Actor=actor });
        if(id is null) return null;
        var current=await c.QuerySingleAsync<BillingCurrent>("""
            SELECT plan_id AS PlanId,status_id AS Status,CASE WHEN status_id='trialing' THEN trial_end_date ELSE subscription_end_date END AS EndDate
            FROM Management.customers WHERE id=@Id
            """,new { Id=id });
        var plans=(await c.QueryAsync<BillingPlan>("""
            SELECT id AS Id,name AS Name,max_users AS MaxUsers,max_tenants AS MaxTenants,max_products AS MaxProducts,monthly_price AS MonthlyPrice
            FROM Management.subscription_plans WHERE is_active AND (id<>'trial' OR id=@PlanId) ORDER BY monthly_price
            """, new { current.PlanId })).ToList();
        var usage=(await c.QueryAsync<BillingUsage>("""
            SELECT t.commercial_name AS CompanyName,
            (SELECT count(*)::int FROM Security.tenant_users WHERE tenant_id=t.id) AS Users,
            (SELECT count(*)::int FROM Security.user_invitations WHERE tenant_id=t.id AND status_id='PENDING' AND expires_at>now()) AS PendingInvitations,
            (SELECT count(*)::int FROM Management.products WHERE tenant_id=t.id) AS Products
            FROM Management.tenants t WHERE t.customer_id=@Id ORDER BY t.commercial_name
            """,new { Id=id })).ToList();
        var history=(await c.QueryAsync<BillingRequest>(BillingRequests+" WHERE q.customer_id=@Id ORDER BY q.created_at DESC LIMIT 100",new { Id=id })).ToList();
        var events=(await c.QueryAsync<SubscriptionEvent>("""
            SELECT plan_id AS PlanId,status_id AS StatusId,end_date AS EndDate,is_active AS IsActive,recorded_at AS RecordedAt,event_kind AS EventKind
            FROM Management.subscription_history WHERE customer_id=@Id ORDER BY recorded_at DESC,id LIMIT 100
            """,new { Id=id })).ToList();
        return new(current.PlanId,current.Status,current.EndDate,plans,usage,history,events);
    }
    public async Task<bool> RequestPlanAsync(Guid tenantId, Guid actor, string planId)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        var id=await c.ExecuteScalarAsync<Guid?>(BillingHolder+" FOR UPDATE OF c",new { TenantId=tenantId, Actor=actor },tx);
        if(id is null) return false;
        var n=await c.ExecuteAsync("""
            INSERT INTO Management.subscription_change_requests(customer_id,requested_by,from_plan_id,target_plan_id,monthly_price)
            SELECT c.id,@Actor,c.plan_id,p.id,p.monthly_price FROM Management.customers c
            JOIN Management.subscription_plans p ON p.id=@PlanId AND p.is_active AND p.id<>'trial'
            WHERE c.id=@Id ON CONFLICT DO NOTHING
            """,new { Id=id, Actor=actor, PlanId=planId },tx);
        tx.Commit();return n==1;
    }
    public async Task<IReadOnlyList<BillingRequest>> GetPlanRequestsAsync(Guid actor)
    {
        using var c=await factory.CreateConnectionAsync();
        return (await c.QueryAsync<BillingRequest>(BillingRequests+" WHERE q.status='PENDING' AND EXISTS(SELECT 1 FROM Security.platform_admins WHERE user_id=@Actor) ORDER BY q.created_at LIMIT 100",new { Actor=actor })).ToList();
    }
    private const string CapacityCheck = """
        SELECT EXISTS(SELECT 1 FROM Management.subscription_plans p WHERE p.id=@PlanId
        AND (p.max_tenants<=0 OR (SELECT count(*) FROM Management.tenants WHERE customer_id=@CustomerId)<=p.max_tenants)
        AND NOT EXISTS(SELECT 1 FROM Management.tenants t WHERE t.customer_id=@CustomerId AND (
            (p.max_users>0 AND ((SELECT count(*) FROM Security.tenant_users WHERE tenant_id=t.id)+
              (SELECT count(*) FROM Security.user_invitations WHERE tenant_id=t.id AND status_id='PENDING' AND expires_at>now()))>p.max_users)
            OR (p.max_products>0 AND (SELECT count(*) FROM Management.products WHERE tenant_id=t.id)>p.max_products)
        )))
        """;
    public async Task<BillingResolution?> ResolvePlanAsync(Guid actor, Guid id, ResolvePlanChange request)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        var customerId=await c.ExecuteScalarAsync<Guid?>("""
            SELECT c.id FROM Management.customers c JOIN Management.subscription_change_requests q ON q.customer_id=c.id
            WHERE q.id=@Id AND EXISTS(SELECT 1 FROM Security.platform_admins WHERE user_id=@Actor) FOR UPDATE OF c
            """,new { Id=id, Actor=actor },tx);
        if(customerId is null)return null;
        var q=await c.QuerySingleOrDefaultAsync<BillingRequest>(BillingRequests+" WHERE q.id=@Id AND q.status='PENDING' FOR UPDATE OF q",new { Id=id },tx);
        if(q is null)return null;
        if(request.Approve)
        {
            if(request.EndDate is null || request.EndDate<=DateTimeOffset.UtcNow ||
               !await c.ExecuteScalarAsync<bool>(CapacityCheck,new { CustomerId=customerId, PlanId=q.TargetPlanId },tx))return null;
            await c.ExecuteAsync("SELECT set_config('clickgest.actor_id',CAST(@Actor AS text),true)",new { Actor=actor },tx);
            var n=await c.ExecuteAsync("""
                UPDATE Management.customers c SET plan_id=p.id,status_id='active',subscription_end_date=@EndDate,updated_at=now()
                FROM Management.subscription_plans p WHERE c.id=@CustomerId AND c.is_active AND p.id=@PlanId AND p.is_active
                AND p.monthly_price=@Price AND c.plan_id IS NOT DISTINCT FROM @FromPlanId
                """,new { CustomerId=customerId, PlanId=q.TargetPlanId, Price=q.MonthlyPrice,q.FromPlanId,request.EndDate },tx);
            if(n!=1)return null;
        }
        await c.ExecuteAsync("""
            UPDATE Management.subscription_change_requests SET status=@Status,resolved_at=now(),resolved_by=@Actor,effective_end_date=@EndDate WHERE id=@Id
            """,new { Id=id,Actor=actor,Status=request.Approve?"APPROVED":"REJECTED",EndDate=request.Approve?request.EndDate:null },tx);
        await c.ExecuteAsync("INSERT INTO Security.platform_audit(user_id,customer_id,action) VALUES(@Actor,@CustomerId,@Action)",
            new { Actor=actor,CustomerId=customerId,Action=request.Approve?"subscription-change":"subscription-reject" },tx);
        var result=await c.QuerySingleAsync<BillingResolution>("""
            SELECT u.email AS Email,p.name AS PlanName FROM Management.subscription_change_requests q
            JOIN Security.users u ON u.id=q.requested_by JOIN Management.subscription_plans p ON p.id=q.target_plan_id WHERE q.id=@Id
            """,new { Id=id },tx);
        tx.Commit();return result;
    }

    public async Task<PlatformMetrics?> GetPlatformMetricsAsync(Guid actor)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.QuerySingleOrDefaultAsync<PlatformMetrics>("""
            SELECT
              (SELECT count(*)::int FROM Management.customers) AS Customers,
              (SELECT count(*)::int FROM Management.customers WHERE is_active) AS EnabledCustomers,
              (SELECT count(*)::int FROM Management.customers WHERE NOT is_active) AS SuspendedCustomers,
              (SELECT count(*)::int FROM Management.customers WHERE is_active AND status_id='trialing' AND trial_end_date>now()) AS TrialCustomers,
              (SELECT count(*)::int FROM Management.tenants) AS Companies,
              (SELECT count(*)::int FROM Security.users WHERE is_active) AS Users,
              (SELECT count(*)::int FROM Management.customers WHERE is_active AND status_id='active' AND (subscription_end_date IS NULL OR subscription_end_date>now())) AS ActiveSubscriptions,
              (SELECT count(*)::int FROM Management.subscription_change_requests WHERE status='PENDING') AS PendingRequests,
              (SELECT COALESCE(sum(p.monthly_price),0) FROM Management.customers q JOIN Management.subscription_plans p ON p.id=q.plan_id
                WHERE q.is_active AND q.status_id='active' AND (q.subscription_end_date IS NULL OR q.subscription_end_date>now())) AS EstimatedMonthly
            WHERE EXISTS(SELECT 1 FROM Security.platform_admins a JOIN Security.users u ON u.id=a.user_id AND u.is_active WHERE a.user_id=@Actor)
            """,new { Actor=actor });
    }
    public async Task<bool> IsPlatformAdminAsync(Guid userId)
    {
        using var c = await factory.CreateConnectionAsync();
        return await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.platform_admins a JOIN Security.users u ON u.id=a.user_id WHERE a.user_id=@UserId AND u.is_active)", new { UserId = userId });
    }
    private sealed record CustomerAdminRow(Guid Id, string FullName, string ContactEmail, string? PlanId, string? StatusId, bool IsActive,
        DateTime? SubscriptionEndDate, DateTime? TrialEndDate);

    private static DateTimeOffset? UtcOffset(DateTime? value) =>
        value is { } date ? new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)) : null;

    public async Task<IReadOnlyList<CustomerAdminDto>> GetCustomersAsync(Guid actor, int offset)
    {
        using var c = await factory.CreateConnectionAsync();
        var rows = await c.QueryAsync<CustomerAdminRow>("""
            SELECT id AS Id, full_name AS FullName, contact_email AS ContactEmail, plan_id AS PlanId,
                   status_id AS StatusId, is_active AS IsActive, subscription_end_date AS SubscriptionEndDate,
                   trial_end_date AS TrialEndDate
            FROM Management.customers
            WHERE EXISTS(SELECT 1 FROM Security.platform_admins WHERE user_id=@Actor)
            ORDER BY id LIMIT 100 OFFSET @Offset
            """, new { Actor = actor, Offset = Math.Max(0, offset) });
        return rows.Select(row => new CustomerAdminDto(row.Id, row.FullName, row.ContactEmail, row.PlanId,
            row.StatusId, row.IsActive, UtcOffset(row.SubscriptionEndDate), UtcOffset(row.TrialEndDate))).ToList();
    }
    // Public catalog only: no customer data, negotiated terms or platform administration.
    public async Task<IReadOnlyList<BillingPlan>> GetPublicPlansAsync()
    {
        using var c = await factory.CreateConnectionAsync();
        return (await c.QueryAsync<BillingPlan>("""
            SELECT id AS Id, name AS Name, max_users AS MaxUsers, max_tenants AS MaxTenants,
                   max_products AS MaxProducts, monthly_price AS MonthlyPrice
            FROM Management.subscription_plans WHERE is_active IS TRUE
            ORDER BY monthly_price, id
            """)).ToList();
    }

    public async Task<IReadOnlyList<PlanDto>> GetPlansAsync(Guid actor)
    {
        using var c = await factory.CreateConnectionAsync();
        return (await c.QueryAsync<PlanDto>("""
            SELECT id AS Id, name AS Name, max_users AS MaxUsers, max_tenants AS MaxTenants, monthly_price AS MonthlyPrice
            FROM Management.subscription_plans
            WHERE EXISTS(SELECT 1 FROM Security.platform_admins WHERE user_id=@Actor) ORDER BY monthly_price
            """, new { Actor = actor })).ToList();
    }
    public async Task<bool> SetSubscriptionAsync(Guid actor, Guid customerId, SetSubscriptionRequest request)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var locked = await c.ExecuteScalarAsync<Guid?>("SELECT id FROM Management.customers WHERE id=@CustomerId AND EXISTS(SELECT 1 FROM Security.platform_admins WHERE user_id=@Actor) FOR UPDATE", new { Actor=actor, CustomerId=customerId }, tx);
        if (locked is null || !await c.ExecuteScalarAsync<bool>(CapacityCheck, new { CustomerId=customerId, request.PlanId },tx)) return false;
        await c.ExecuteAsync("SELECT set_config('clickgest.actor_id',CAST(@Actor AS text),true)",new { Actor=actor },tx);
        var n = await c.ExecuteAsync("""
            UPDATE Management.customers SET plan_id=@PlanId,status_id=@StatusId,
              subscription_end_date=@EndDate,
              trial_end_date=CASE WHEN @StatusId='trialing' THEN @EndDate ELSE trial_end_date END,updated_at=now()
            WHERE id=@CustomerId AND EXISTS(SELECT 1 FROM Security.platform_admins WHERE user_id=@Actor)
              AND EXISTS(SELECT 1 FROM Management.subscription_plans WHERE id=@PlanId)
              AND EXISTS(SELECT 1 FROM Management.subscription_statuses WHERE id=@StatusId)
            """, new { Actor = actor, CustomerId = customerId, request.PlanId, request.StatusId, request.EndDate }, tx);
        if (n == 0) return false;
        await c.ExecuteAsync("INSERT INTO Security.platform_audit(user_id,customer_id,action) VALUES(@Actor,@CustomerId,'subscription-change')", new { Actor = actor, CustomerId = customerId }, tx);
        tx.Commit(); return true;
    }
    public async Task<bool> SetCustomerStatusAsync(Guid actor, Guid customerId, bool active)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        await c.ExecuteAsync("SELECT set_config('clickgest.actor_id',CAST(@Actor AS text),true)",new { Actor=actor },tx);
        var n = await c.ExecuteAsync("""
            UPDATE Management.customers SET is_active=@Active, updated_at=now()
            WHERE id=@CustomerId AND EXISTS(SELECT 1 FROM Security.platform_admins WHERE user_id=@Actor)
            """, new { Actor = actor, CustomerId = customerId, Active = active }, tx);
        if (n == 0) return false;
        await c.ExecuteAsync("INSERT INTO Security.platform_audit(user_id,customer_id,action) VALUES(@Actor,@CustomerId,@Action)", new { Actor = actor, CustomerId = customerId, Action = active ? "activate" : "suspend" }, tx);
        tx.Commit(); return true;
    }
    public async Task<IReadOnlyList<MemberDto>> GetMembersAsync(Guid tenantId)
    {
        using var c = await factory.CreateConnectionAsync();
        return (await c.QueryAsync<MemberDto>("""
            SELECT u.id AS UserId,u.email,u.full_name,tu.role_id,r.name AS RoleName
            FROM Security.tenant_users tu JOIN Security.users u ON u.id=tu.user_id
            LEFT JOIN Security.roles r ON r.id=tu.role_id AND r.tenant_id=tu.tenant_id
            WHERE tu.tenant_id=@TenantId ORDER BY u.email LIMIT 100
            """, new { TenantId = tenantId })).ToList();
    }
    // Npgsql exposes timestamptz as UTC DateTime by default. Keep the public
    // DateTimeOffset DTO independent from Dapper's constructor materialization.
    private sealed record InvitationRow(Guid Id, string Email, Guid? RoleId, string Status, DateTime ExpiresAt);

    public async Task<IReadOnlyList<InvitationDto>> GetInvitationsAsync(Guid tenantId)
    {
        using var c = await factory.CreateConnectionAsync();
        var rows = await c.QueryAsync<InvitationRow>("""
            SELECT id AS Id, email AS Email, role_id AS RoleId,
                   CASE WHEN status_id='PENDING' AND expires_at<=now() THEN 'EXPIRED' ELSE status_id END AS Status,
                   expires_at AS ExpiresAt
            FROM Security.user_invitations
            WHERE tenant_id=@TenantId
            ORDER BY created_at DESC LIMIT 100
            """, new { TenantId = tenantId });

        return rows.Select(row => new InvitationDto(row.Id, row.Email, row.RoleId, row.Status,
            new DateTimeOffset(DateTime.SpecifyKind(row.ExpiresAt, DateTimeKind.Utc)))).ToList();
    }
    // Materialize scalar columns with Dapper; PostgreSQL arrays can be exposed
    // with provider-specific CLR types and fail positional record construction.
    private sealed record RoleDetailRow(Guid Id, string Name, string? Description, bool IsActive, string? TemplateCode, string PermissionsJson);
    private static RoleDetailDto ToRoleDetail(RoleDetailRow row) => new(row.Id, row.Name, row.Description,
        row.IsActive, row.TemplateCode, JsonSerializer.Deserialize<string[]>(row.PermissionsJson) ?? []);

    public async Task<RoleCatalogDto> GetRoleCatalogAsync(Guid tenantId)
    {
        using var c = await factory.CreateConnectionAsync();
        var roles = (await c.QueryAsync<RoleDetailRow>("""
            SELECT r.id AS Id, r.name AS Name, r.description AS Description, r.is_active AS IsActive,
                   CASE WHEN r.name='Owner' THEN 'owner' ELSE r.template_code END AS TemplateCode,
                   array_to_json(ARRAY(SELECT p.code::text FROM Security.role_permissions rp
                         JOIN Security.permissions p ON p.id=rp.permission_id
                         WHERE rp.role_id=r.id AND p.is_active ORDER BY p.code))::text AS PermissionsJson
            FROM Security.roles r WHERE r.tenant_id=@TenantId
            ORDER BY CASE WHEN r.name='Owner' THEN 0 WHEN r.template_code IS NOT NULL THEN 1 ELSE 2 END, r.name
            """, new { TenantId = tenantId })).Select(ToRoleDetail).ToList();
        var activeCodes = (await c.QueryAsync<string>("SELECT code FROM Security.permissions WHERE is_active")).ToHashSet(StringComparer.Ordinal);
        return new(roles, RoleCatalog.Permissions.Where(p => activeCodes.Contains(p.Code)).ToList(), RoleCatalog.FutureRoles);
    }

    private static Task<int> AuditRole(IDbConnection c, IDbTransaction tx, Guid tenantId, Guid actor, Guid roleId,
        string action, object? before, CreateRoleRequest after) =>
        c.ExecuteAsync("""
            INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id,old_values,new_values)
            VALUES(@TenantId,@Actor,@Action,'Role',@Id,CAST(@Before AS jsonb),CAST(@After AS jsonb))
            """, new { TenantId = tenantId, Actor = actor, Action = action, Id = roleId,
                Before = before is null ? null : JsonSerializer.Serialize(before),
                After = JsonSerializer.Serialize(new { Name = after.Name.Trim(), Description = after.Description?.Trim(), Permissions = after.Permissions.Distinct().Order().ToArray() }) }, tx);

    private static async Task<bool> ValidateRoleWrite(IDbConnection c, IDbTransaction tx, Guid tenantId, Guid actor, CreateRoleRequest request, Guid? roleId)
    {
        if (!RoleCatalog.IsValid(request)) return false;
        // Serialize edits/creation within the tenant, including case-insensitive duplicate checks.
        await c.ExecuteScalarAsync<Guid?>("SELECT id FROM Management.tenants WHERE id=@TenantId FOR UPDATE", new { TenantId = tenantId }, tx);
        if (!await c.ExecuteScalarAsync<bool>(OwnerCheck, new { TenantId = tenantId, Actor = actor }, tx)) return false;
        if (await c.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM Security.roles WHERE tenant_id=@TenantId
                AND lower(btrim(name))=lower(@Name) AND (CAST(@RoleId AS uuid) IS NULL OR id<>@RoleId))
            """, new { TenantId = tenantId, Name = request.Name.Trim(), RoleId = roleId }, tx)) return false;
        var codes = request.Permissions.Distinct().ToArray();
        return await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.permissions WHERE code=ANY(@Codes) AND is_active", new { Codes = codes }, tx) == codes.Length;
    }
    private static Task<int> GrantPermissions(IDbConnection c, IDbTransaction tx, Guid roleId, string[] codes) =>
        c.ExecuteAsync("""
            INSERT INTO Security.role_permissions(role_id,permission_id)
            SELECT @Id,id FROM Security.permissions WHERE code=ANY(@Codes) AND is_active
            """, new { Id = roleId, Codes = codes.Distinct().ToArray() }, tx);

    public async Task<Guid?> CreateRoleAsync(Guid tenantId, Guid actor, CreateRoleRequest request)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        if (!await ValidateRoleWrite(c, tx, tenantId, actor, request, null)) return null;
        var id = Guid.NewGuid();
        await c.ExecuteAsync("INSERT INTO Security.roles(id,tenant_id,name,description) VALUES(@Id,@TenantId,@Name,@Description)",
            new { Id = id, TenantId = tenantId, Name = request.Name.Trim(), Description = request.Description?.Trim() }, tx);
        await GrantPermissions(c, tx, id, request.Permissions);
        await AuditRole(c, tx, tenantId, actor, id, AuditActions.Create, null, request);
        tx.Commit(); return id;
    }

    public async Task<bool> UpdateRoleAsync(Guid tenantId, Guid actor, Guid roleId, CreateRoleRequest request)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        if (!await ValidateRoleWrite(c, tx, tenantId, actor, request, roleId)) return false;
        var originalRow = await c.QuerySingleOrDefaultAsync<RoleDetailRow>("""
            SELECT r.id AS Id, r.name AS Name, r.description AS Description, r.is_active AS IsActive, r.template_code AS TemplateCode,
                   array_to_json(ARRAY(SELECT p.code::text FROM Security.role_permissions rp JOIN Security.permissions p ON p.id=rp.permission_id WHERE rp.role_id=r.id ORDER BY p.code))::text AS PermissionsJson
            FROM Security.roles r WHERE r.id=@Id AND r.tenant_id=@TenantId AND r.template_code IS NULL AND r.name<>'Owner' AND r.is_active FOR UPDATE
            """, new { Id = roleId, TenantId = tenantId }, tx);
        if (originalRow is null) return false;
        var original = ToRoleDetail(originalRow);
        var changed = await c.ExecuteAsync("""
            UPDATE Security.roles SET name=@Name, description=@Description
            WHERE id=@Id AND tenant_id=@TenantId AND template_code IS NULL AND name<>'Owner' AND is_active
            """, new { Id = roleId, TenantId = tenantId, Name = request.Name.Trim(), Description = request.Description?.Trim() }, tx);
        if (changed == 0) return false;
        var before = original.Permissions.ToHashSet(StringComparer.Ordinal);
        await c.ExecuteAsync("DELETE FROM Security.role_permissions WHERE role_id=@Id", new { Id = roleId }, tx);
        await GrantPermissions(c, tx, roleId, request.Permissions);
        if (!before.SetEquals(request.Permissions))
            await c.ExecuteAsync("""
                UPDATE Security.user_sessions s SET revoked_at=now()
                WHERE s.tenant_id=@TenantId AND s.revoked_at IS NULL AND EXISTS(
                    SELECT 1 FROM Security.tenant_users tu WHERE tu.tenant_id=s.tenant_id AND tu.user_id=s.user_id AND tu.role_id=@Id)
                """, new { Id = roleId, TenantId = tenantId }, tx);
        await AuditRole(c, tx, tenantId, actor, roleId, AuditActions.Update, new { original.Name, original.Description, original.Permissions }, request);
        tx.Commit(); return true;
    }
    // Serialize invitation reservations and membership allocation with the same customer lock.
    private static Task<int?> LockInvitationPlanAsync(IDbConnection c, IDbTransaction tx, Guid tenantId) =>
        c.QuerySingleOrDefaultAsync<int?>("""
            SELECT p.max_users FROM Management.tenants t JOIN Management.customers c ON c.id=t.customer_id
            JOIN Management.subscription_plans p ON p.id=c.plan_id
            WHERE t.id=@TenantId AND t.is_subscription_active AND c.is_active
              AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
            FOR UPDATE OF c
            """, new { TenantId = tenantId }, tx);

    public async Task<InviteAttempt> InviteAsync(Guid tenantId, Guid actor, InviteRequest request)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        if (!await c.ExecuteScalarAsync<bool>(OwnerCheck, new { TenantId = tenantId, Actor = actor }, tx)) return new(null, InvitationIssue.Invalid);
        var max = await LockInvitationPlanAsync(c, tx, tenantId);
        if (max is null) return new(null, InvitationIssue.SubscriptionUnavailable);
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        // Membership takes precedence over a historical or still-pending invitation.
        // Both checks are scoped to this tenant, under the customer lock.
        if (await c.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM Security.tenant_users tu JOIN Security.users u ON u.id=tu.user_id
                 WHERE tu.tenant_id=@TenantId AND lower(btrim(u.email))=@Email)
            """, new { TenantId = tenantId, Email = normalizedEmail }, tx)) return new(null, InvitationIssue.AlreadyMember);
        if (await c.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM Security.user_invitations i WHERE i.tenant_id=@TenantId
                 AND lower(btrim(i.email))=@Email AND i.status_id='PENDING' AND i.expires_at>now())
            """, new { TenantId = tenantId, Email = normalizedEmail }, tx)) return new(null, InvitationIssue.AlreadyPending);
        var roleValid = await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.roles WHERE id=@RoleId AND tenant_id=@TenantId AND is_active AND name<>'Owner')", new { request.RoleId, TenantId = tenantId }, tx);
        if (!roleValid) return new(null, InvitationIssue.Invalid);
        // A pending, unexpired invitation reserves a seat until acceptance, cancellation or expiry.
        if (max.Value > 0)
        {
            var allocated = await c.ExecuteScalarAsync<int>("""
                SELECT ((SELECT count(*) FROM Security.tenant_users WHERE tenant_id=@TenantId) +
                    (SELECT count(*) FROM Security.user_invitations i
                     JOIN Security.roles r ON r.id=i.role_id AND r.tenant_id=i.tenant_id
                     WHERE i.tenant_id=@TenantId AND i.status_id='PENDING' AND i.expires_at>now() AND r.is_active AND r.name<>'Owner'
                       AND NOT EXISTS(SELECT 1 FROM Security.tenant_users tu JOIN Security.users u ON u.id=tu.user_id
                           WHERE tu.tenant_id=i.tenant_id AND lower(btrim(u.email))=i.email)))::int
                """, new { TenantId = tenantId }, tx);
            if (allocated >= max.Value) return new(null, InvitationIssue.CapacityReached);
        }
        var id = Guid.NewGuid(); var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)); var expires = DateTimeOffset.UtcNow.AddDays(2);
        await c.ExecuteAsync("""
            INSERT INTO Security.user_invitations(id,tenant_id,role_id,email,token,invited_by,status_id,expires_at,delivered_by_email)
            VALUES(@Id,@TenantId,@RoleId,@Email,@Hash,@Actor,'PENDING',@Expires,true)
            """, new { Id = id, TenantId = tenantId, request.RoleId, Email = normalizedEmail, Hash = Hash(token), Actor = actor, Expires = expires }, tx);
        await Audit(c, tx, tenantId, actor, AuditActions.Create, "Invitation", id);
        tx.Commit(); return new(new InviteResult(id, token, expires), InvitationIssue.None);
    }
    // Only email-delivered, live invitations may disclose the invited address or account state.
    // Preview is read-only; acceptance repeats all checks under transaction locks.
    private sealed record InvitePreviewRow(string Email, string CompanyName, string RoleName, bool RequiresNewAccount, bool RequiresName,
        bool SubscriptionAvailable, bool HasCapacity);
    public async Task<InvitationPreviewResult> PreviewInviteAsync(string token)
    {
        using var c = await factory.CreateConnectionAsync();
        var row = await c.QuerySingleOrDefaultAsync<InvitePreviewRow>("""
            SELECT i.email AS Email,t.commercial_name AS CompanyName,r.name AS RoleName,
                   (u.id IS NULL) AS RequiresNewAccount,
                   (u.id IS NULL OR NULLIF(btrim(u.full_name),'') IS NULL) AS RequiresName,
                   COALESCE(t.is_subscription_active AND c.is_active AND p.max_users IS NOT NULL
                      AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now()))),false) AS SubscriptionAvailable,
                   COALESCE(p.max_users<=0 OR (SELECT count(*) FROM Security.tenant_users tu WHERE tu.tenant_id=i.tenant_id)<p.max_users,false) AS HasCapacity
            FROM Security.user_invitations i
            JOIN Security.roles r ON r.id=i.role_id AND r.tenant_id=i.tenant_id
            JOIN Management.tenants t ON t.id=i.tenant_id
            JOIN Management.customers c ON c.id=t.customer_id
            LEFT JOIN Management.subscription_plans p ON p.id=c.plan_id
            LEFT JOIN Security.users u ON lower(btrim(u.email))=i.email
            WHERE i.token=@Hash AND i.delivered_by_email AND i.status_id='PENDING' AND i.expires_at>now()
              AND r.is_active AND r.name<>'Owner'
              AND (u.id IS NULL OR u.is_active)
              AND NOT EXISTS(SELECT 1 FROM Security.tenant_users tu WHERE tu.tenant_id=i.tenant_id AND tu.user_id=u.id)
            """, new { Hash = Hash(token) });
        if (row is null) return new(null, InvitationIssue.Invalid);
        if (!row.SubscriptionAvailable) return new(null, InvitationIssue.SubscriptionUnavailable);
        if (!row.HasCapacity) return new(null, InvitationIssue.CapacityReached);
        return new(new InvitationPreviewDto(row.Email, row.CompanyName, row.RoleName, row.RequiresNewAccount, row.RequiresName), InvitationIssue.None);
    }

    private sealed record InviteRow(Guid Id, Guid TenantId, Guid RoleId, string Email, bool DeliveredByEmail);
    private sealed record InviteUser(Guid Id, string PasswordHash, bool IsActive, string FullName);
    public async Task<InvitationIssue> AcceptAsync(AcceptInviteRequest request, Guid? authenticatedUserId = null)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        var invite = await c.QuerySingleOrDefaultAsync<InviteRow>("""
            SELECT i.id AS Id,i.tenant_id AS TenantId,i.role_id AS RoleId,i.email AS Email,i.delivered_by_email AS DeliveredByEmail FROM Security.user_invitations i
            JOIN Security.roles r ON r.id=i.role_id AND r.tenant_id=i.tenant_id
            WHERE i.token=@Hash AND i.status_id='PENDING' AND i.expires_at>now()
              AND r.is_active AND r.name<>'Owner' FOR UPDATE OF i
            """, new { Hash = Hash(request.Token) }, tx);
        if (invite is null || (authenticatedUserId.HasValue && !invite.DeliveredByEmail)) return InvitationIssue.Invalid;
        // Serialize membership allocation per customer; the plan limit is enforced in the same transaction.
        var max = await LockInvitationPlanAsync(c, tx, invite.TenantId);
        if (max is null) return InvitationIssue.SubscriptionUnavailable;
        var existing = await c.QuerySingleOrDefaultAsync<InviteUser>("SELECT id AS Id,password_hash AS PasswordHash,is_active AS IsActive,full_name AS FullName FROM Security.users WHERE lower(btrim(email))=@Email FOR UPDATE", new { invite.Email }, tx);
        Guid userId;
        if (existing is not null)
        {
            if (!existing.IsActive) return InvitationIssue.Invalid;
            if (authenticatedUserId.HasValue)
            {
                if (authenticatedUserId.Value != existing.Id) return InvitationIssue.Invalid;
            }
            else if (!passwords.Verify(request.Password, existing.PasswordHash)) return InvitationIssue.Invalid;
            userId = existing.Id;
            if (string.IsNullOrWhiteSpace(existing.FullName))
            {
                if (string.IsNullOrWhiteSpace(request.FullName)) return InvitationIssue.Invalid;
                await c.ExecuteAsync("UPDATE Security.users SET full_name=@FullName WHERE id=@Id", new { FullName = request.FullName.Trim(), Id = userId }, tx);
            }
        }
        else
        {
            if (authenticatedUserId.HasValue || string.IsNullOrWhiteSpace(request.FullName)) return InvitationIssue.Invalid;
            userId = Guid.NewGuid();
            await c.ExecuteAsync("INSERT INTO Security.users(id,email,password_hash,full_name) VALUES(@Id,@Email,@PasswordHash,@FullName)",
                new { Id = userId, invite.Email, PasswordHash = passwords.Hash(request.Password), FullName = request.FullName.Trim() }, tx);
        }
        if (await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.tenant_users WHERE tenant_id=@TenantId AND user_id=@UserId)", new { invite.TenantId, UserId = userId }, tx)) return InvitationIssue.Invalid;
        var count = await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.tenant_users WHERE tenant_id=@TenantId", new { invite.TenantId }, tx);
        if (max.Value > 0 && count >= max.Value) return InvitationIssue.CapacityReached;
        await c.ExecuteAsync("INSERT INTO Security.tenant_users(tenant_id,user_id,role_id) VALUES(@TenantId,@UserId,@RoleId)", new { invite.TenantId, UserId = userId, invite.RoleId }, tx);
        // New invitations are delivered only to the recipient email, unlike historical shared codes.
        if (invite.DeliveredByEmail)
            await c.ExecuteAsync("UPDATE Security.users SET email_verified_at=COALESCE(email_verified_at,now()) WHERE id=@Id", new { Id = userId }, tx);
        await c.ExecuteAsync("UPDATE Security.user_invitations SET status_id='ACCEPTED',accepted_at=now() WHERE id=@Id", new { invite.Id }, tx);
        await c.ExecuteAsync("DELETE FROM Security.onboarding_sessions WHERE user_id=@userId", new { userId }, tx);
        await Audit(c, tx, invite.TenantId, userId, AuditActions.Create, "TenantUser", userId);
        tx.Commit(); return InvitationIssue.None;
    }
    public async Task<bool> AssignRoleAsync(Guid tenantId, Guid actor, Guid userId, Guid roleId)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        if (!await c.ExecuteScalarAsync<bool>(OwnerCheck, new { TenantId = tenantId, Actor = actor }, tx)) return false;
        var n = await c.ExecuteAsync("""
            UPDATE Security.tenant_users tu SET role_id=@RoleId
            FROM Security.roles old,Security.roles next
            WHERE tu.tenant_id=@TenantId AND tu.user_id=@UserId AND old.id=tu.role_id
              AND old.tenant_id=tu.tenant_id AND old.name<>'Owner' AND next.id=@RoleId
              AND next.tenant_id=tu.tenant_id AND next.is_active AND next.name<>'Owner' AND tu.role_id<>@RoleId
            """, new { TenantId = tenantId, UserId = userId, RoleId = roleId }, tx);
        if (n == 0) return false;
        await c.ExecuteAsync("UPDATE Security.user_sessions SET revoked_at=now() WHERE tenant_id=@TenantId AND user_id=@UserId AND revoked_at IS NULL", new { TenantId = tenantId, UserId = userId }, tx);
        await Audit(c, tx, tenantId, actor, AuditActions.Update, "TenantUser", userId); tx.Commit(); return true;
    }
    public async Task<bool> RemoveMemberAsync(Guid tenantId, Guid actor, Guid userId)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        if (!await c.ExecuteScalarAsync<bool>(OwnerCheck, new { TenantId = tenantId, Actor = actor }, tx)) return false;
        var n = await c.ExecuteAsync("""
            DELETE FROM Security.tenant_users tu USING Security.roles r
            WHERE tu.tenant_id=@TenantId AND tu.user_id=@UserId AND r.id=tu.role_id AND r.tenant_id=tu.tenant_id AND r.name<>'Owner'
            """, new { TenantId = tenantId, UserId = userId }, tx);
        if (n == 0) return false;
        await c.ExecuteAsync("UPDATE Security.user_sessions SET revoked_at=now() WHERE tenant_id=@TenantId AND user_id=@UserId AND revoked_at IS NULL", new { TenantId = tenantId, UserId = userId }, tx);
        await Audit(c, tx, tenantId, actor, AuditActions.Delete, "TenantUser", userId); tx.Commit(); return true;
    }
    public async Task<bool> CancelInviteAsync(Guid tenantId, Guid actor, Guid inviteId)
    {
        using var c = await factory.CreateConnectionAsync(); using var tx = c.BeginTransaction();
        if (!await c.ExecuteScalarAsync<bool>(OwnerCheck, new { TenantId = tenantId, Actor = actor }, tx)) return false;
        var n = await c.ExecuteAsync("UPDATE Security.user_invitations SET status_id='CANCELED' WHERE id=@Id AND tenant_id=@TenantId AND status_id='PENDING'", new { Id = inviteId, TenantId = tenantId }, tx);
        if (n == 0) return false;
        await Audit(c, tx, tenantId, actor, AuditActions.Update, "Invitation", inviteId); tx.Commit(); return true;
    }
}
