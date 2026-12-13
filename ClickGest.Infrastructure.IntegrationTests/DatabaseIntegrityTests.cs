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

public sealed class DatabaseIntegrityTests(IsolatedPostgres db):IClassFixture<IsolatedPostgres>
{
    [Fact]
    public async Task CrossTenantRoleAndCaseInsensitiveDuplicateAreRejected()
    {
        await using var c=new NpgsqlConnection(db.ConnectionString);await c.OpenAsync();
        var a=Guid.NewGuid();var b=Guid.NewGuid();var ca=Guid.NewGuid();var cb=Guid.NewGuid();var user=Guid.NewGuid();var role=Guid.NewGuid();
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email) VALUES
              (@ca,'A','A-INT','a-integr@example.com'),(@cb,'B','B-INT','b-integr@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name) VALUES (@a,@ca,'A'),(@b,@cb,'B');
            INSERT INTO Security.users(id,email,password_hash,full_name) VALUES (@user,'integr@example.com','fixture-only','Test');
            INSERT INTO Security.roles(id,tenant_id,name) VALUES (@role,@b,'Other');
            """,new {a,b,ca,cb,user,role});
        var fk=await Assert.ThrowsAsync<PostgresException>(()=>c.ExecuteAsync("INSERT INTO Security.tenant_users(tenant_id,user_id,role_id) VALUES(@a,@user,@role)",new {a,user,role}));
        Assert.Equal("23503",fk.SqlState);
        var unique=await Assert.ThrowsAsync<PostgresException>(()=>c.ExecuteAsync("INSERT INTO Security.users(email,password_hash,full_name) VALUES('INTEGR@example.com','fixture-only','Duplicate')"));
        Assert.Equal("23505",unique.SqlState);
    }
    private sealed class CapturedDelivery : IAccountTokenDelivery
    {
        public bool IsConfigured=>true;
        public string? Code {get;private set;}
        public Task SendAsync(string email,string purpose,string token){Code=token;return Task.CompletedTask;}
    }

    [Fact]
    public async Task VerificationAndResetAreSingleUseAndResetRevokesSessions()
    {
        await using var c=new NpgsqlConnection(db.ConnectionString);await c.OpenAsync();
        var user=Guid.NewGuid();var tenant=Guid.NewGuid();var customer=Guid.NewGuid();var session=Guid.NewGuid();
        await c.ExecuteAsync("""
            INSERT INTO Management.customers(id,full_name,tax_id,contact_email) VALUES(@customer,'Recovery','RECOVERY','recovery-saas@example.com');
            INSERT INTO Management.tenants(id,customer_id,commercial_name) VALUES(@tenant,@customer,'Recovery');
            INSERT INTO Security.users(id,email,password_hash,full_name) VALUES(@user,'recovery@example.com','fixture-only','Recovery');
            INSERT INTO Security.user_sessions(id,user_id,tenant_id,refresh_token_hash,refresh_token_expires_at)
              VALUES(@session,@user,@tenant,'fixture-session-hash',now()+interval '1 day');
            """,new {customer,tenant,user,session});
        await using var dataSource=NpgsqlDataSource.Create(db.ConnectionString);
        var delivery=new CapturedDelivery();var hasher=new PasswordHasher();
        var recovery=new AccountRecovery(new NpgsqlConnectionFactory(dataSource),hasher,delivery,NullLogger<AccountRecovery>.Instance);
        await recovery.RequestAsync("recovery@example.com","verify");
        Assert.NotNull(delivery.Code);
        var verify=delivery.Code!;
        Assert.True(await recovery.RedeemAsync(verify,"verify"));
        Assert.False(await recovery.RedeemAsync(verify,"verify"));
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT email_verified_at IS NOT NULL FROM Security.users WHERE id=@user",new {user}));
        await recovery.RequestAsync("recovery@example.com","reset");
        Assert.NotNull(delivery.Code);
        var reset=delivery.Code!;
        var credential=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        Assert.False(await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.account_tokens WHERE token_hash=@reset)",new {reset}));
        Assert.True(await recovery.RedeemAsync(reset,"reset",credential));
        Assert.False(await recovery.RedeemAsync(reset,"reset",credential));
        var hash=await c.ExecuteScalarAsync<string>("SELECT password_hash FROM Security.users WHERE id=@user",new {user});
        Assert.True(hasher.Verify(credential,hash!));
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT revoked_at IS NOT NULL FROM Security.user_sessions WHERE id=@session",new {session}));
    }
    [Fact]
    public async Task RollbackRevertsAllRowsAndMigrationIsRepeatable()
    {
        await using var c=new NpgsqlConnection(db.ConnectionString);await c.OpenAsync();
        var id=Guid.NewGuid();
        await using(var tx=await c.BeginTransactionAsync())
        {
            await c.ExecuteAsync("INSERT INTO Management.customers(id,full_name,tax_id,contact_email) VALUES(@id,'Rollback','ROLLBACK','rollback@example.com')",new {id},tx);
            await tx.RollbackAsync();
        }
        Assert.False(await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.customers WHERE id=@id)",new {id}));
        var file=Path.Combine(AppContext.BaseDirectory,"Sql","Migrations","0005_saas_foundations.sql");
        await c.ExecuteAsync(await File.ReadAllTextAsync(file));
        Assert.Equal(5,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.permissions WHERE code IN ('roles.read','roles.manage','users.read','users.manage','tenant.manage')"));
    }
}
