using ClickGest.Tests;
using ClickGest.Application.Features.Accounts;
using ClickGest.Infrastructure.Persistence.Context;
using ClickGest.Infrastructure.Persistence.Dapper;
using ClickGest.Shared.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Dapper;
using Npgsql;
using Xunit;

namespace ClickGest.Infrastructure.IntegrationTests;

public sealed class DatabaseIntegrityTests(IsolatedPostgres db) : IClassFixture<IsolatedPostgres>
{
    [Fact]
    public async Task MadridDatabaseDefaultPreservesUtcInstantsAndBackendSessions()
    {
        // No session timezone override: use the actual default of the migrated database.
        await using var admin = new NpgsqlConnection(db.ConnectionString);
        await admin.OpenAsync();
        Assert.Equal("Europe/Madrid", await admin.ExecuteScalarAsync<string>("SHOW TimeZone"));
        Assert.Equal(1, await admin.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.schema_migrations WHERE version='0027_database_timezone.sql'"));
        Assert.Equal(13, await admin.ExecuteScalarAsync<int>("SELECT extract(hour FROM TIMESTAMPTZ '2026-01-15 12:00:00+00')::int"));
        Assert.Equal(14, await admin.ExecuteScalarAsync<int>("SELECT extract(hour FROM TIMESTAMPTZ '2026-07-15 12:00:00+00')::int"));

        var legacy = new DapperContext(db.ConnectionString);
        using var sync = legacy.CreateConnection();
        using var asyncConnection = await legacy.CreateConnectionAsync();
        Assert.Equal("UTC", await sync.ExecuteScalarAsync<string>("SHOW TimeZone"));
        Assert.Equal("UTC", await asyncConnection.ExecuteScalarAsync<string>("SHOW TimeZone"));

        const string instantSql = "SELECT TIMESTAMPTZ '2026-07-15 12:00:00+00'";
        var expected = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(expected, await admin.ExecuteScalarAsync<DateTime>(instantSql));
        Assert.Equal(expected, await sync.ExecuteScalarAsync<DateTime>(instantSql));
        Assert.Equal(expected, await asyncConnection.ExecuteScalarAsync<DateTime>(instantSql));
        Assert.Equal(12, await sync.ExecuteScalarAsync<int>("SELECT extract(hour FROM TIMESTAMPTZ '2026-07-15 12:00:00+00')::int"));
    }

    [Fact]
    public async Task MigrationJournalIsIdempotentAndBootstrapRejectsExistingDatabase()
    {
        Assert.Equal(0, await ClickGest.Infrastructure.Persistence.PostgresMigrator.RunAsync(db.ConnectionString));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ClickGest.Infrastructure.Persistence.PostgresMigrator.RunAsync(db.ConnectionString, initializeEmpty: true));
        await using var c = new NpgsqlConnection(db.ConnectionString); await c.OpenAsync();
        Assert.True(await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.schema_migrations") >= 12);
    }

    [Fact]
    public async Task RetiringHistoricalAdministratorPreservesMembershipAndDoesNotPromote()
    {
        await using var c = new NpgsqlConnection(db.ConnectionString); await c.OpenAsync();
        var customer=Guid.NewGuid(); var tenant=Guid.NewGuid(); var user=Guid.NewGuid(); var legacy=Guid.NewGuid();
        var active=Guid.NewGuid(); var historical=Guid.NewGuid(); var session=Guid.NewGuid(); var custom=Guid.NewGuid();
        await using var tx=await c.BeginTransactionAsync();
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email)
              VALUES(@customer,'Role retirement','RETIRE-INT','retire-admin@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name) VALUES(@tenant,@customer,'Role retirement');
            INSERT INTO Security.users(id,email,password_hash,full_name)
              VALUES(@user,'retired-admin@example.com','fixture-only','Member');
            INSERT INTO Security.roles(id,tenant_id,name) VALUES
              (@legacy,@tenant,'CG:LegacyAdministrator'),(@custom,@tenant,'Administrador anterior personalizado');
            INSERT INTO Security.role_permissions(role_id,permission_id)
              SELECT @legacy,id FROM Security.permissions WHERE code IN ('roles.read','users.read');
            INSERT INTO Security.tenant_users(tenant_id,user_id,role_id) VALUES(@tenant,@user,@legacy);
            INSERT INTO Security.user_invitations(id,tenant_id,role_id,email,token,status_id,expires_at) VALUES
              (@active,@tenant,@legacy,'pending-retire@example.com','fixture-retire-pending','PENDING',now()+interval '1 day'),
              (@historical,@tenant,@legacy,'expired-retire@example.com','fixture-retire-expired','PENDING',now()-interval '1 day');
            INSERT INTO Security.user_sessions(id,user_id,tenant_id,refresh_token_hash,refresh_token_expires_at)
              VALUES(@session,@user,@tenant,'fixture-retire-session',now()+interval '1 day');
            """,new { customer,tenant,user,legacy,custom,active,historical,session },tx);
        var reader=await c.ExecuteScalarAsync<Guid>("SELECT id FROM Security.roles WHERE tenant_id=@tenant AND template_code='reader'",new { tenant },tx);
        var migration=Path.Combine(AppContext.BaseDirectory,"Sql","Migrations","0023_remove_legacy_administrator.sql");
        await c.ExecuteAsync(await File.ReadAllTextAsync(migration),transaction:tx);
        Assert.Equal(0,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.roles WHERE id=@legacy",new { legacy },tx));
        Assert.Equal(1,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.roles WHERE id=@custom",new { custom },tx));
        Assert.Equal(reader,await c.ExecuteScalarAsync<Guid>("SELECT role_id FROM Security.tenant_users WHERE tenant_id=@tenant AND user_id=@user",new { tenant,user },tx));
        Assert.Equal(reader,await c.ExecuteScalarAsync<Guid>("SELECT role_id FROM Security.user_invitations WHERE id=@active",new { active },tx));
        Assert.Null(await c.ExecuteScalarAsync<Guid?>("SELECT role_id FROM Security.user_invitations WHERE id=@historical",new { historical },tx));
        Assert.Equal("PENDING",await c.ExecuteScalarAsync<string>("SELECT status_id FROM Security.user_invitations WHERE id=@historical",new { historical },tx));
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT revoked_at IS NOT NULL FROM Security.user_sessions WHERE id=@session",new { session },tx));
        var codes=(await c.QueryAsync<string>("""
            SELECT p.code FROM Security.effective_tenant_roles er JOIN Security.role_permissions rp ON rp.role_id=er.role_id
            JOIN Security.permissions p ON p.id=rp.permission_id AND p.is_active
            WHERE er.tenant_id=@tenant AND er.user_id=@user ORDER BY p.code
            """,new { tenant,user },tx)).ToArray();
        Assert.Equal(new[]{"roles.read"},codes);
        Assert.Equal(4,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.audit_logs WHERE tenant_id=@tenant AND new_values->>'Migration'='0023'",new { tenant },tx));
        await tx.CommitAsync();
    }

    [Fact]
    public async Task RetirementRejectsReaderWithAdditionalPrivileges()
    {
        await using var c=new NpgsqlConnection(db.ConnectionString); await c.OpenAsync();
        await using var tx=await c.BeginTransactionAsync();
        var customer=Guid.NewGuid(); var tenant=Guid.NewGuid(); var user=Guid.NewGuid(); var legacy=Guid.NewGuid();
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email)
              VALUES(@customer,'Unsafe retirement','RETIRE-UNSAFE','unsafe-retirement@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name) VALUES(@tenant,@customer,'Unsafe retirement');
            INSERT INTO Security.users(id,email,password_hash,full_name)
              VALUES(@user,'unsafe-retired-admin@example.com','fixture-only','Member');
            INSERT INTO Security.roles(id,tenant_id,name) VALUES(@legacy,@tenant,'CG:LegacyAdministrator');
            INSERT INTO Security.role_permissions(role_id,permission_id)
              SELECT @legacy,id FROM Security.permissions WHERE code IN ('roles.read','users.read');
            INSERT INTO Security.tenant_users(tenant_id,user_id,role_id) VALUES(@tenant,@user,@legacy);
            INSERT INTO Security.role_permissions(role_id,permission_id)
              SELECT r.id,p.id FROM Security.roles r CROSS JOIN Security.permissions p
              WHERE r.tenant_id=@tenant AND r.template_code='reader' AND p.code='users.manage';
            """,new { customer,tenant,user,legacy },tx);
        var migration=Path.Combine(AppContext.BaseDirectory,"Sql","Migrations","0023_remove_legacy_administrator.sql");
        var sql=await File.ReadAllTextAsync(migration);
        var ex=await Assert.ThrowsAsync<PostgresException>(()=>c.ExecuteAsync(sql,transaction:tx));
        Assert.Contains("0023: review inactive historical assignments",ex.MessageText);
        await tx.RollbackAsync();
    }

    [Fact]
    public async Task CrossTenantRoleAndCaseInsensitiveDuplicateAreRejected()
    {
        await using var c = new NpgsqlConnection(db.ConnectionString); await c.OpenAsync();
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var ca = Guid.NewGuid(); var cb = Guid.NewGuid(); var user = Guid.NewGuid(); var role = Guid.NewGuid();
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email) VALUES
              (@ca,'A','A-INT','a-integr@example.com'),(@cb,'B','B-INT','b-integr@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name) VALUES (@a,@ca,'A'),(@b,@cb,'B');
            INSERT INTO Security.users(id,email,password_hash,full_name) VALUES (@user,'integr@example.com','fixture-only','Test');
            INSERT INTO Security.roles(id,tenant_id,name) VALUES (@role,@b,'Other');
            """, new { a, b, ca, cb, user, role });
        var fk = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("INSERT INTO Security.tenant_users(tenant_id,user_id,role_id) VALUES(@a,@user,@role)", new { a, user, role }));
        Assert.Equal("23503", fk.SqlState);
        var unique = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync("INSERT INTO Security.users(email,password_hash,full_name) VALUES('INTEGR@example.com','fixture-only','Duplicate')"));
        Assert.Equal("23505", unique.SqlState);
    }
    [Fact]
    public async Task InvitationsMaterializeUtcExpiryNullableRoleAndRemainTenantScoped()
    {
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.OpenAsync();
        var customer = Guid.NewGuid(); var tenant = Guid.NewGuid(); var otherTenant = Guid.NewGuid();
        var role = Guid.NewGuid(); var pending = Guid.NewGuid(); var expired = Guid.NewGuid(); var other = Guid.NewGuid();
        // Whole seconds allow exact comparison across PostgreSQL's microsecond resolution.
        var future = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(1);
        var past = future.AddDays(-2);
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email)
              VALUES(@customer,'Invitation Test','INV-MAPPING','inv-mapping@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name)
              VALUES(@tenant,@customer,'Invitation A'),(@otherTenant,@customer,'Invitation B');
            INSERT INTO Security.roles(id,tenant_id,name) VALUES(@role,@tenant,'Viewer');
            INSERT INTO Security.user_invitations(id,tenant_id,role_id,email,token,status_id,expires_at)
              VALUES(@pending,@tenant,@role,'pending@example.com','test-invitation-pending','PENDING',@future),
                    (@expired,@tenant,NULL,'expired@example.com','test-invitation-expired','PENDING',@past),
                    (@other,@otherTenant,NULL,'other@example.com','test-invitation-other','PENDING',@future);
            """, new { customer, tenant, otherTenant, role, pending, expired, other, future, past });

        await using var dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        var store = new AdministrationStore(new NpgsqlConnectionFactory(dataSource), new PasswordHasher());
        var invitations = await store.GetInvitationsAsync(tenant);

        Assert.Equal(2, invitations.Count);
        var active = Assert.Single(invitations, x => x.Id == pending);
        Assert.Equal(role, active.RoleId);
        Assert.Equal("pending@example.com", active.Email);
        Assert.Equal("PENDING", active.Status);
        Assert.Equal(future, active.ExpiresAt);
        Assert.Equal(TimeSpan.Zero, active.ExpiresAt.Offset);
        var ended = Assert.Single(invitations, x => x.Id == expired);
        Assert.Null(ended.RoleId);
        Assert.Equal("EXPIRED", ended.Status);
        Assert.Equal(past, ended.ExpiresAt);
        Assert.Equal(TimeSpan.Zero, ended.ExpiresAt.Offset);
        Assert.DoesNotContain(invitations, x => x.Id == other);
    }

    [Fact]
    public async Task PlatformCustomerListingReturnsUtcExpirationAndRequiresOperator()
    {
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.OpenAsync();
        var actor = Guid.NewGuid(); var ordinaryUser = Guid.NewGuid();
        var active = Guid.NewGuid(); var trial = Guid.NewGuid();
        var expiry = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddDays(10);
        var trialExpiry = expiry.AddDays(-5);
        await c.ExecuteAsync("""
            INSERT INTO Security.users(id,email,password_hash,full_name)
              VALUES(@actor,'platform-dates@example.com','fixture-only','Platform operator'),
                    (@ordinaryUser,'platform-dates-member@example.com','fixture-only','Member');
            INSERT INTO Security.platform_admins(user_id) VALUES(@actor);
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email,plan_id,status_id,subscription_end_date,trial_end_date)
              VALUES(@active,'Active dates','PLAT-DATE-A','platform-date-a@example.com','basic','active',@expiry,NULL),
                    (@trial,'Trial dates','PLAT-DATE-T','platform-date-t@example.com','trial','trialing',NULL,@trialExpiry);
            """, new { actor, ordinaryUser, active, trial, expiry, trialExpiry });

        await using var dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        var store = new AdministrationStore(new NpgsqlConnectionFactory(dataSource), new PasswordHasher());
        var customers = await store.GetCustomersAsync(actor, 0);
        var activeCustomer = Assert.Single(customers, x => x.Id == active);
        Assert.Equal(expiry, activeCustomer.SubscriptionEndDate);
        Assert.Equal(TimeSpan.Zero, activeCustomer.SubscriptionEndDate!.Value.Offset);
        Assert.Null(activeCustomer.TrialEndDate);
        var trialCustomer = Assert.Single(customers, x => x.Id == trial);
        Assert.Null(trialCustomer.SubscriptionEndDate);
        Assert.Equal(trialExpiry, trialCustomer.TrialEndDate);
        Assert.Equal(TimeSpan.Zero, trialCustomer.TrialEndDate!.Value.Offset);
        Assert.NotEmpty(await store.GetPlansAsync(actor));
        Assert.Empty(await store.GetCustomersAsync(ordinaryUser, 0));
        Assert.Empty(await store.GetPlansAsync(ordinaryUser));
    }

    private sealed class CapturedDelivery : IAccountTokenDelivery
    {
        public bool IsConfigured => true;
        public string? Code { get; private set; }
        public Task SendAsync(string email, string purpose, string token) { Code = token; return Task.CompletedTask; }
    }

    [Fact]
    public async Task VerificationAndResetAreSingleUseAndResetRevokesSessions()
    {
        await using var c = new NpgsqlConnection(db.ConnectionString); await c.OpenAsync();
        var user = Guid.NewGuid(); var tenant = Guid.NewGuid(); var customer = Guid.NewGuid(); var session = Guid.NewGuid();
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email) VALUES(@customer,'Recovery','RECOVERY','recovery-saas@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name) VALUES(@tenant,@customer,'Recovery');
            INSERT INTO Security.users(id,email,password_hash,full_name) VALUES(@user,'recovery@example.com','fixture-only','Recovery');
            INSERT INTO Security.user_sessions(id,user_id,tenant_id,refresh_token_hash,refresh_token_expires_at)
              VALUES(@session,@user,@tenant,'fixture-session-hash',now()+interval '1 day');
            """, new { customer, tenant, user, session });
        await using var dataSource = NpgsqlDataSource.Create(db.ConnectionString);
        var delivery = new CapturedDelivery(); var hasher = new PasswordHasher();
        var recovery = new AccountRecovery(new NpgsqlConnectionFactory(dataSource), hasher, delivery, NullLogger<AccountRecovery>.Instance);
        await recovery.RequestAsync("recovery@example.com", "verify");
        Assert.NotNull(delivery.Code);
        var verify = delivery.Code!;
        Assert.True(await recovery.RedeemAsync(verify, "verify"));
        Assert.False(await recovery.RedeemAsync(verify, "verify"));
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT email_verified_at IS NOT NULL FROM Security.users WHERE id=@user", new { user }));
        await recovery.RequestAsync("recovery@example.com", "reset");
        Assert.NotNull(delivery.Code);
        var reset = delivery.Code!;
        var credential = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        Assert.False(await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.account_tokens WHERE token_hash=@reset)", new { reset }));
        Assert.True(await recovery.RedeemAsync(reset, "reset", credential));
        Assert.False(await recovery.RedeemAsync(reset, "reset", credential));
        var hash = await c.ExecuteScalarAsync<string>("SELECT password_hash FROM Security.users WHERE id=@user", new { user });
        Assert.True(hasher.Verify(credential, hash!));
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT revoked_at IS NOT NULL FROM Security.user_sessions WHERE id=@session", new { session }));
    }
    [Fact]
    public async Task RollbackRevertsAllRowsAndMigrationIsRepeatable()
    {
        await using var c = new NpgsqlConnection(db.ConnectionString); await c.OpenAsync();
        var id = Guid.NewGuid();
        await using (var tx = await c.BeginTransactionAsync())
        {
            await c.ExecuteAsync("INSERT INTO Management.customers(id,full_name,tax_id,contact_email) VALUES(@id,'Rollback','ROLLBACK','rollback@example.com')", new { id }, tx);
            await tx.RollbackAsync();
        }
        Assert.False(await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.customers WHERE id=@id)", new { id }));
        var file = Path.Combine(AppContext.BaseDirectory, "Sql", "Migrations", "0005_saas_foundations.sql");
        await c.ExecuteAsync(await File.ReadAllTextAsync(file));
        Assert.Equal(5, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.permissions WHERE code IN ('roles.read','roles.manage','users.read','users.manage','tenant.manage')"));
    }

    [Fact]
    public async Task CommercialReferencesRejectCrossTenantParentsAndAcceptOwnTenant()
    {
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.OpenAsync();
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var ca = Guid.NewGuid(); var cb = Guid.NewGuid();
        var user = Guid.NewGuid();
        var category = Guid.NewGuid(); var supplier = Guid.NewGuid();
        var client = Guid.NewGuid(); var product = Guid.NewGuid();
        var sale = Guid.NewGuid(); var ownProduct = Guid.NewGuid();
        var args = new { a, b, ca, cb, user, category, supplier, client, product, sale, ownProduct };
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email) VALUES
              (@ca,'A','COMM-A','comm-a@example.com'),(@cb,'B','COMM-B','comm-b@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name) VALUES (@a,@ca,'A'),(@b,@cb,'B');
            INSERT INTO Security.users(id,email,password_hash,full_name) VALUES (@user,'comm@example.com','fixture-only','Test');
            INSERT INTO Management.categories(id,tenant_id,name) VALUES (@category,@b,'Category B');
            INSERT INTO Management.suppliers(id,tenant_id,company_name) VALUES (@supplier,@b,'Supplier B');
            INSERT INTO Management.business_clients(id,tenant_id,full_name) VALUES (@client,@b,'Client B');
            INSERT INTO Management.products(id,tenant_id,name,category_id,supplier_id)
              VALUES (@product,@b,'Product B',@category,@supplier),(@ownProduct,@a,'Product A',NULL,NULL);
            INSERT INTO Management.sales(id,tenant_id,user_id,invoice_number,total_amount)
              VALUES (@sale,@a,@user,'COMM-SALE',10);
            """, args);

        string[] crossTenantWrites =
        [
            "UPDATE Management.products SET category_id=@category WHERE id=@ownProduct",
            "UPDATE Management.products SET supplier_id=@supplier WHERE id=@ownProduct",
            "UPDATE Management.sales SET business_client_id=@client WHERE id=@sale",
            "INSERT INTO Management.sale_items(tenant_id,sale_id,product_id,quantity,unit_price,total_line) VALUES(@a,@sale,@product,1,10,10)",
            "INSERT INTO Management.sale_items(tenant_id,sale_id,product_id,quantity,unit_price,total_line) VALUES(@b,@sale,@product,1,10,10)",
            "INSERT INTO Management.inventory_logs(tenant_id,product_id,movement_type,quantity,previous_stock,new_stock) VALUES(@a,@product,'RESTOCK',1,0,1)"
        ];
        foreach (var statement in crossTenantWrites)
        {
            var fk = await Assert.ThrowsAsync<PostgresException>(() => c.ExecuteAsync(statement, args));
            Assert.Equal("23503", fk.SqlState);
        }

        Assert.Equal(1, await c.ExecuteAsync("""
            INSERT INTO Management.sale_items(tenant_id,sale_id,product_id,quantity,unit_price,total_line)
            VALUES(@a,@sale,@ownProduct,1,10,10)
            """, args));
        Assert.Equal(1, await c.ExecuteAsync("""
            INSERT INTO Management.inventory_logs(tenant_id,product_id,movement_type,quantity,previous_stock,new_stock)
            VALUES(@a,@ownProduct,'RESTOCK',1,0,1)
            """, args));

        // Nullable parent deletion must not clear the product's tenant.
        await c.ExecuteAsync("DELETE FROM Management.categories WHERE id=@category", args);
        Assert.True(await c.ExecuteScalarAsync<bool>(
            "SELECT tenant_id=@b AND category_id IS NULL FROM Management.products WHERE id=@product", args));
        await c.ExecuteAsync("DELETE FROM Management.suppliers WHERE id=@supplier", args);
        Assert.True(await c.ExecuteScalarAsync<bool>(
            "SELECT tenant_id=@b AND supplier_id IS NULL FROM Management.products WHERE id=@product", args));

        var migration = Path.Combine(AppContext.BaseDirectory, "Sql", "Migrations", "0007_commercial_tenant_integrity.sql");
        await c.ExecuteAsync(await File.ReadAllTextAsync(migration));
        Assert.Equal(1, await c.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM Management.sale_items WHERE sale_id=@sale AND tenant_id=@a", args));
    }
}
