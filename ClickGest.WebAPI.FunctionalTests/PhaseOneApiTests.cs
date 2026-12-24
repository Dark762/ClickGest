using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using ClickGest.Tests;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class PhaseOneApiTests(IsolatedPostgres db):IClassFixture<IsolatedPostgres>
{
    private sealed record Tenant(Guid Id, Guid RoleId);
    private sealed record LoginResponse(string? AccessToken,string? RefreshToken,Tenant? Tenant);
    private sealed record Registration(string FullName,string TaxId,string DocumentTypeId,string ContactEmail,string CommercialName,string UserFullName,string UserEmail,string Password,string TaxIdTenant);
    private sealed record LoginRequest(string Email,string Password,Guid? TenantId=null);
    private static string TestCredential()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(16))+"!a";
    private WebApplicationFactory<Program> Factory()
    {
        // Minimal hosting resolves some config at builder creation; process-local values only.
        Environment.SetEnvironmentVariable("ConnectionStrings__clickgest",db.ConnectionString);
        Environment.SetEnvironmentVariable("Authentication__Jwt__SigningKey",Convert.ToHexString(RandomNumberGenerator.GetBytes(48)));
        Environment.SetEnvironmentVariable("Authentication__RateLimit__PermitLimit","200");
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b=>b.UseEnvironment("Development"));
    }
    private static async Task Register(HttpClient client,string name,string email,string credential)
    {
        using var r=await client.PostAsJsonAsync("/api/Customers",new Registration(name,name,"NIF",email,name,name,email,credential,name+"-T"));
        Assert.Equal(HttpStatusCode.Created,r.StatusCode);
    }
    private static async Task<LoginResponse> Login(HttpClient client,string email,string credential)
    {
        using var r=await client.PostAsJsonAsync("/api/auth/login",new LoginRequest(email,credential));
        Assert.Equal(HttpStatusCode.OK,r.StatusCode);
        var result=await r.Content.ReadFromJsonAsync<LoginResponse>();Assert.NotNull(result?.Tenant);Assert.False(string.IsNullOrEmpty(result.AccessToken));return result;
    }
    private static void Authenticate(HttpClient c,LoginResponse r)=>c.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",r.AccessToken);
    [Fact]
    public async Task RegistrationAuthRefreshPermissionsIsolationAndRevocation()
    {
        await using var factory=Factory();
        using var anonymous=factory.CreateClient();
        string ca=TestCredential(),cb=TestCredential();
        await Register(anonymous,"API-A","api-a@example.com",ca);
        await Register(anonymous,"API-B","api-b@example.com",cb);
        using(var wrong=await anonymous.PostAsJsonAsync("/api/auth/login",new LoginRequest("api-a@example.com",TestCredential())))
            Assert.Equal(HttpStatusCode.Unauthorized,wrong.StatusCode);
        var a=await Login(anonymous,"api-a@example.com",ca);var b=await Login(anonymous,"api-b@example.com",cb);
        using var clientA=factory.CreateClient();Authenticate(clientA,a);
        Assert.Equal(HttpStatusCode.OK,(await clientA.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await clientA.GetAsync($"/api/tenant/roles/{a.Tenant!.RoleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await clientA.GetAsync($"/api/tenant/roles/{b.Tenant!.RoleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await clientA.GetAsync("/api/platform/customers")).StatusCode);
        using(var malicious=await clientA.PostAsJsonAsync("/api/tenant/admin/invitations",new {Email="x@example.com",RoleId=b.Tenant.RoleId}))
            Assert.Equal(HttpStatusCode.NotFound,malicious.StatusCode);
        using var refreshed=await anonymous.PostAsJsonAsync("/api/auth/refresh",new {a.RefreshToken});
        Assert.Equal(HttpStatusCode.OK,refreshed.StatusCode);
        var next=await refreshed.Content.ReadFromJsonAsync<LoginResponse>();Assert.NotNull(next);
        Assert.Equal(HttpStatusCode.Unauthorized,(await clientA.GetAsync("/api/auth/me")).StatusCode);
        Authenticate(clientA,next);
        Assert.Equal(HttpStatusCode.NoContent,(await clientA.PostAsync("/api/auth/logout",null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await clientA.GetAsync("/api/auth/me")).StatusCode);
        using var clientB=factory.CreateClient();Authenticate(clientB,b);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("UPDATE Security.users SET is_active=false WHERE email='api-b@example.com'");
        Assert.Equal(HttpStatusCode.Unauthorized,(await clientB.GetAsync("/api/tenant/roles")).StatusCode);
    }
    [Fact]
    public async Task AppearanceIsAuthenticatedScopedAndSeparatedByPlatform()
    {
        await using var factory=Factory();
        using var anonymous=factory.CreateClient();
        const string endpoint="/api/me/appearance/";
        Assert.Equal(HttpStatusCode.Unauthorized,(await anonymous.GetAsync(endpoint+"web")).StatusCode);
        var credential=TestCredential();
        await Register(anonymous,"THEME-A","theme-a@example.com",credential);
        await Register(anonymous,"THEME-B","theme-b@example.com",credential);
        using var a=factory.CreateClient(); Authenticate(a,await Login(anonymous,"theme-a@example.com",credential));
        using var b=factory.CreateClient(); Authenticate(b,await Login(anonymous,"theme-b@example.com",credential));
        Assert.Equal(HttpStatusCode.NoContent,(await a.PutAsJsonAsync(endpoint+"web",new {Mode="dark"})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await a.PutAsJsonAsync(endpoint+"mobile",new {Mode="light"})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await a.PutAsJsonAsync(endpoint+"desktop",new {Mode="system"})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await a.PutAsJsonAsync(endpoint+"web",new {Mode="unknown"})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await a.GetAsync(endpoint+"tablet")).StatusCode);
        async Task<string?> Mode(HttpClient c,string platform)
        {
            using var response=await c.GetAsync(endpoint+platform); response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<Appearance>())?.Mode;
        }
        Assert.Equal("dark",await Mode(a,"web"));
        Assert.Equal("light",await Mode(a,"mobile"));
        Assert.Equal("system",await Mode(a,"desktop"));
        Assert.Null(await Mode(b,"web"));
        Assert.Equal(HttpStatusCode.NoContent,(await a.PutAsJsonAsync(endpoint+"web",new {Mode="light"})).StatusCode);
        Assert.Equal("light",await Mode(a,"web"));
    }
    private sealed record Appearance(string? Mode);

    private sealed record Invitation(string Token);
    private sealed record Acceptance(string Token,string Password,string FullName);
    [Fact]
    public async Task OwnerInvitesMemberAndLimitedRoleCannotManage()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"API-INV","api-inv@example.com",credential);
        var owner=await Login(anon,"api-inv@example.com",credential);
        using var client=factory.CreateClient();Authenticate(client,owner);
        await using(var c=new NpgsqlConnection(db.ConnectionString))
            await c.ExecuteAsync("UPDATE Management.customers SET plan_id='premium' WHERE contact_email='api-inv@example.com'");
        using var created=await client.PostAsJsonAsync("/api/tenant/admin/roles",new {Name="Viewer",Permissions=new[]{"roles.read","users.read"}});
        Assert.Equal(HttpStatusCode.Created,created.StatusCode);
        var roleId=await created.Content.ReadFromJsonAsync<Guid>();
        using var invited=await client.PostAsJsonAsync("/api/tenant/admin/invitations",new {Email="viewer@example.com",RoleId=roleId});
        Assert.Equal(HttpStatusCode.Created,invited.StatusCode);
        var code=await invited.Content.ReadFromJsonAsync<Invitation>();Assert.NotNull(code);
        var newCredential=TestCredential();var acceptance=new Acceptance(code.Token,newCredential,"Viewer");
        Assert.Equal(HttpStatusCode.NoContent,(await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept",acceptance)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept",acceptance)).StatusCode);
        var viewer=await Login(anon,"viewer@example.com",newCredential);
        using var limited=factory.CreateClient();Authenticate(limited,viewer);
        Assert.Equal(HttpStatusCode.OK,(await limited.GetAsync("/api/tenant/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await limited.PostAsJsonAsync("/api/tenant/admin/roles",new {Name="Escalate",Permissions=new[]{"roles.manage"}})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await limited.GetAsync("/api/platform/customers")).StatusCode);
    }
    [Fact]
    public async Task DuplicateOnboardingDoesNotLeaveOrphans()
    {
        await using var factory=Factory();
        using var client=factory.CreateClient();
        var credential=TestCredential();
        var body=new Registration("Race","RACE","NIF","race@example.com","Race","Race","race@example.com",credential,"RACE-T");
        var requests=await Task.WhenAll(client.PostAsJsonAsync("/api/Customers",body),client.PostAsJsonAsync("/api/Customers",body));
        Assert.Contains(requests,x=>x.StatusCode==HttpStatusCode.Created);
        Assert.Contains(requests,x=>x.StatusCode==HttpStatusCode.Conflict);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(1,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.customers WHERE tax_id='RACE'"));
        Assert.Equal(1,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.users WHERE email='race@example.com'"));
        Assert.Equal(1,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.tenants t JOIN Management.customers c ON t.customer_id=c.id WHERE c.tax_id='RACE'"));
        foreach(var r in requests)r.Dispose();
    }

    [Fact]
    public async Task OnboardingAuditUsesPersistedIdentifiersAndNeverSerializesCredentials()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var credential = TestCredential();
        await Register(client,"AUDIT-UUID","audit-uuid@example.com",credential);
        await using var c = new NpgsqlConnection(db.ConnectionString);
        var ids = await c.QuerySingleAsync<(Guid Customer,Guid Tenant,Guid User,Guid Role,string PasswordHash)>("""
            SELECT customer.id, t.id, u.id, r.id, u.password_hash
            FROM Management.customers customer
            JOIN Management.tenants t ON t.customer_id=customer.id
            JOIN Security.tenant_users tu ON tu.tenant_id=t.id
            JOIN Security.users u ON u.id=tu.user_id
            JOIN Security.roles r ON r.id=tu.role_id AND r.tenant_id=t.id
            WHERE customer.contact_email='audit-uuid@example.com'
            """);
        var rows = (await c.QueryAsync<(string EntityName,Guid EntityId,Guid UserId,string Json)>("""
            SELECT entity_name,entity_id,user_id,new_values::text
            FROM Security.audit_logs WHERE tenant_id=@Tenant
            """, new { ids.Tenant })).ToList();
        Assert.Equal(5,rows.Count);
        var expected = new Dictionary<string,Guid>
        {
            ["Customer"]=ids.Customer, ["Tenant"]=ids.Tenant, ["User"]=ids.User,
            ["Role"]=ids.Role, ["TenantUser"]=ids.User
        };
        foreach(var row in rows)
        {
            Assert.Equal(expected[row.EntityName],row.EntityId);
            Assert.Equal(ids.User,row.UserId);
            Assert.DoesNotContain(credential,row.Json);
            Assert.DoesNotContain(ids.PasswordHash,row.Json);
            Assert.DoesNotContain("PasswordHash",row.Json,StringComparison.OrdinalIgnoreCase);
            using var json=System.Text.Json.JsonDocument.Parse(row.Json);
            if(row.EntityName=="TenantUser")
            {
                Assert.Equal(ids.Tenant,json.RootElement.GetProperty("TenantId").GetGuid());
                Assert.Equal(ids.User,json.RootElement.GetProperty("UserId").GetGuid());
                Assert.Equal(ids.Role,json.RootElement.GetProperty("RoleId").GetGuid());
            }
            else Assert.Equal(row.EntityId,json.RootElement.GetProperty("Id").GetGuid());
        }
    }
}
