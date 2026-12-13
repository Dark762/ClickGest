using ClickGest.Tests;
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
