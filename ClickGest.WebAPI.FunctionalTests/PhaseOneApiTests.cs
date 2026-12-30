using System.Net;
using System.IO.Compression;
using System.Xml.Linq;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using ClickGest.Tests;
using Ops = ClickGest.Application.Features.Operations;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using ClickGest.Application.Features.Accounts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Collections.Concurrent;
using Npgsql;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class PhaseOneApiTests(IsolatedPostgres db) : IClassFixture<IsolatedPostgres>
{
    private sealed record Tenant(Guid Id, Guid RoleId);
    private sealed record LoginResponse(string? AccessToken, string? RefreshToken, Tenant? Tenant, bool RequiresOnboarding = false, string? OnboardingToken = null, bool IsPlatformSession = false, bool CanManageSubscription = false, bool IsBillingOnly = false);
    private sealed record Business(string Name, string DocumentTypeId, string DocumentNumber, string CountryId = "ES");
    private sealed class CapturedMail : IAccountTokenDelivery
    {
        public bool IsConfigured => true;
        public ConcurrentDictionary<string, (string Purpose, string Code)> Messages { get; } = new();
        public bool FailInvitations { get; set; }
        public Task SendAsync(string email, string purpose, string token)
        {
            if (FailInvitations && purpose == "invitation") throw new InvalidOperationException("Test SMTP failure");
            Messages[email] = (purpose, token); return Task.CompletedTask;
        }
    }
    private readonly CapturedMail mail = new();
    private sealed record LoginRequest(string Email, string Password, Guid? TenantId = null, bool CompanyAccess = false);
    private static string TestCredential() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) + "!a";
    private WebApplicationFactory<Program> Factory()
    {
        // Minimal hosting resolves some config at builder creation; process-local values only.
        Environment.SetEnvironmentVariable("ConnectionStrings__clickgest", db.ConnectionString);
        Environment.SetEnvironmentVariable("Authentication__Jwt__SigningKey", Convert.ToHexString(RandomNumberGenerator.GetBytes(48)));
        Environment.SetEnvironmentVariable("Authentication__RateLimit__PermitLimit", "200");
        Environment.SetEnvironmentVariable("Operations__InventoryAlertsEnabled", "false");
        Environment.SetEnvironmentVariable("Operations__AlertMailEnabled", "false");
        return new WebApplicationFactory<Program>().WithWebHostBuilder(b => { b.UseEnvironment("Development"); b.ConfigureTestServices(services => { services.RemoveAll<IAccountTokenDelivery>(); services.AddSingleton<IAccountTokenDelivery>(mail); }); });
    }
    [Fact]
    public async Task BackendDataSourcePinsUtcDespiteMadridDatabaseDefault()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var connections = scope.ServiceProvider.GetRequiredService<ClickGest.Shared.Abstractions.IDbConnectionFactory>();
        using var sync = connections.CreateConnection();
        sync.Open();
        Assert.Equal("UTC", await sync.ExecuteScalarAsync<string>("SHOW TimeZone"));
        using var asyncConnection = await connections.CreateConnectionAsync();
        Assert.Equal("UTC", await asyncConnection.ExecuteScalarAsync<string>("SHOW TimeZone"));
        await using var admin = new NpgsqlConnection(db.ConnectionString);
        await admin.OpenAsync();
        Assert.Equal("Europe/Madrid", await admin.ExecuteScalarAsync<string>("SHOW TimeZone"));
    }

    private async Task<string> VerifiedAccount(HttpClient client, string email, string credential)
    {
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/registration/start", new { Email = email, Password = credential })).StatusCode);
        var message = mail.Messages[email]; Assert.Equal("registration", message.Purpose);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/registration/verify", new { Email = email, Password = credential, Token = message.Code })).StatusCode);
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var reply = await login.Content.ReadFromJsonAsync<LoginResponse>(); Assert.NotNull(reply); Assert.True(reply.RequiresOnboarding);
        Assert.Null(reply.AccessToken); Assert.Null(reply.RefreshToken); Assert.Null(reply.Tenant); Assert.NotNull(reply.OnboardingToken);
        return reply.OnboardingToken!;
    }
    private static async Task<HttpResponseMessage> Limited(HttpClient client, string token, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, "/api/registration/" + path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Onboarding", token);
        return await client.SendAsync(request);
    }
    private async Task Register(HttpClient client, string name, string email, string credential)
    {
        var token = await VerifiedAccount(client, email, credential);
        Assert.Equal(HttpStatusCode.NoContent, (await Limited(client, token, HttpMethod.Put, "profile", new { FullName = name })).StatusCode);
        using var r = await Limited(client, token, HttpMethod.Post, "business", new Business(name, "NIF", name));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
    }
    private static async Task<LoginResponse> Login(HttpClient client, string email, string credential)
    {
        using var r = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var result = await r.Content.ReadFromJsonAsync<LoginResponse>(); Assert.NotNull(result?.Tenant); Assert.False(string.IsNullOrEmpty(result.AccessToken)); return result;
    }
    private static void Authenticate(HttpClient c, LoginResponse r) => c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", r.AccessToken);
    [Fact]
    public async Task AccountCompanyCapacityAndPasswordRevocationAreScoped()
    {
        await using var factory=Factory(); using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"MULTI-PRIMARY","multi-primary@example.com",credential);
        await Register(anon,"MULTI-OTHER","multi-other@example.com",credential);
        using var owner=factory.CreateClient(); using var other=factory.CreateClient();
        Authenticate(owner,await Login(anon,"multi-primary@example.com",credential));
        Authenticate(other,await Login(anon,"multi-other@example.com",credential));
        using var ping=await anon.GetAsync("/api/public/connectivity");
        Assert.Equal(HttpStatusCode.NoContent,ping.StatusCode);
        Assert.True(ping.Headers.CacheControl?.NoStore == true);
        var request=new Business("Segunda empresa","NIF","MULTI-SECOND");
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync("/api/me/companies",request)).StatusCode);
        await using(var c=new NpgsqlConnection(db.ConnectionString))
            await c.ExecuteAsync("UPDATE Management.customers SET plan_id='premium' WHERE contact_email='multi-primary@example.com'");
        using var created=await owner.PostAsJsonAsync("/api/me/companies",request);
        Assert.Equal(HttpStatusCode.Created,created.StatusCode);
        var result=await created.Content.ReadFromJsonAsync<CompanyCreation>();
        Assert.NotNull(result); Assert.NotNull(result.Id);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync("/api/me/companies",request)).StatusCode);
        var companies=await owner.GetFromJsonAsync<MyCompany[]>("/api/me/companies");
        Assert.Equal(2,companies!.Length);
        Assert.All(companies,company=>{
            Assert.NotNull(company.BillingAccountId);
            Assert.Equal(5,company.MaxTenants);
            Assert.Equal(2,company.UsedTenants);
            Assert.Equal("ES",company.CountryId);
        });
        Assert.Single(companies.Select(x=>x.BillingAccountId).Distinct());
        using var billing=await owner.GetAsync("/api/tenant/subscription");
        Assert.Equal(HttpStatusCode.OK,billing.StatusCode);
        using var billingJson=System.Text.Json.JsonDocument.Parse(await billing.Content.ReadAsStringAsync());
        Assert.Contains(billingJson.RootElement.GetProperty("events").EnumerateArray(),x=>x.GetProperty("planId").GetString()=="premium");
        Assert.Contains(companies,x=>x.Id==result.Id&&x.Available);
        using var renamed=await owner.PutAsJsonAsync("/api/me/companies/current",new CompanyDetailsUpdate("Empresa principal editada","Razón de prueba","Dirección de prueba","28001"));
        Assert.Equal(HttpStatusCode.NoContent,renamed.StatusCode);
        var edited=await owner.GetFromJsonAsync<CompanyDetails>("/api/me/companies/current");
        Assert.Equal("Empresa principal editada",edited!.Name);
        var otherDetails=await other.GetFromJsonAsync<CompanyDetails>("/api/me/companies/current");
        Assert.NotEqual(edited.Id,otherDetails!.Id);
        var otherCompanies=await other.GetFromJsonAsync<MyCompany[]>("/api/me/companies");
        Assert.Single(otherCompanies!); Assert.DoesNotContain(otherCompanies!,x=>x.Id==result.Id);
        // Membership in someone else's company must not leak plan details or consume a seat on one's own plan.
        var catalog=await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        var employee=Assert.Single(catalog!.Roles,r=>r.TemplateCode=="employee");
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync("/api/tenant/admin/invitations",new {Email="multi-other@example.com",RoleId=employee.Id})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await other.PostAsJsonAsync("/api/tenant/admin/invitations/accept-session",new {Token=mail.Messages["multi-other@example.com"].Code})).StatusCode);
        var memberships=await other.GetFromJsonAsync<MyCompany[]>("/api/me/companies");
        Assert.Equal(2,memberships!.Length);
        var invited=Assert.Single(memberships,x=>x.Id==edited.Id);
        Assert.Null(invited.BillingAccountId);Assert.Null(invited.PlanName);Assert.Null(invited.MaxTenants);Assert.Null(invited.UsedTenants);
        var own=Assert.Single(memberships,x=>x.Id==otherDetails.Id);
        Assert.NotNull(own.BillingAccountId);Assert.Equal(1,own.UsedTenants);Assert.Equal(1,own.MaxTenants);
        using var inviteLogin=await anon.PostAsJsonAsync("/api/auth/login",new LoginRequest("multi-other@example.com",credential,edited.Id,true));
        Assert.Equal(HttpStatusCode.OK,inviteLogin.StatusCode);
        using var invitedSession=factory.CreateClient();
        Authenticate(invitedSession,(await inviteLogin.Content.ReadFromJsonAsync<LoginResponse>())!);
        Assert.Equal(HttpStatusCode.Forbidden,(await invitedSession.GetAsync("/api/me/companies/current")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await invitedSession.PostAsJsonAsync("/api/me/companies",new Business("No autorizado","NIF","MULTI-BLOCKED"))).StatusCode);
        using var switched=await anon.PostAsJsonAsync("/api/auth/login",new { Email="multi-primary@example.com", Password=credential,TenantId=result.Id,CompanyAccess=true,ClientPlatform="web",ClientOs="Windows",ClientBrowser="Edge" });
        Assert.Equal(HttpStatusCode.OK,switched.StatusCode);
        var reply=await switched.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.Equal(result.Id,reply!.Tenant!.Id);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync("/api/me/profile",new { FullName="Nombre actualizado" })).StatusCode);
        var sessions=await owner.GetFromJsonAsync<MySession[]>("/api/me/sessions");
        var otherSessions=await other.GetFromJsonAsync<MySession[]>("/api/me/sessions");
        Assert.NotNull(sessions); Assert.NotNull(otherSessions);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.DeleteAsync($"/api/me/sessions/{otherSessions![0].Id}")).StatusCode);
        var identified=Assert.Single(sessions!,x=>x.ClientBrowser=="Edge");
        Assert.Equal("web",identified.ClientPlatform); Assert.Equal("Windows",identified.ClientOs); Assert.NotNull(identified.StartedAt);
        using var refreshed=await anon.PostAsJsonAsync("/api/auth/refresh",new {RefreshToken=reply.RefreshToken});
        Assert.Equal(HttpStatusCode.OK,refreshed.StatusCode);
        var rotated=(await refreshed.Content.ReadFromJsonAsync<LoginResponse>())!;
        var afterRefresh=await owner.GetFromJsonAsync<MySession[]>("/api/me/sessions");
        var same=Assert.Single(afterRefresh!,x=>x.Id==identified.Id);
        Assert.Equal(identified.StartedAt,same.StartedAt); Assert.Equal("Edge",same.ClientBrowser);
        using var remote=factory.CreateClient(); Authenticate(remote,rotated);
        Assert.Equal(HttpStatusCode.OK,(await owner.DeleteAsync("/api/me/sessions/others")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await remote.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await anon.PostAsJsonAsync("/api/auth/refresh",new {RefreshToken=rotated.RefreshToken})).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await owner.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await other.GetAsync("/api/auth/me")).StatusCode);
        Assert.True(Assert.Single((await owner.GetFromJsonAsync<MySession[]>("/api/me/sessions"))!).Current);
        var newCredential=TestCredential();
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PostAsJsonAsync("/api/me/password",new ChangeMyPassword(credential,newCredential))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await owner.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await other.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await anon.PostAsJsonAsync("/api/auth/login",new LoginRequest("multi-primary@example.com",credential,result.Id,true))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await anon.PostAsJsonAsync("/api/auth/login",new LoginRequest("multi-primary@example.com",newCredential,result.Id,true))).StatusCode);
    }
    [Fact]
    public async Task OnboardingRollsBackWhenAuditFailsAndCanRetry()
    {
        await using var factory=Factory();using var client=factory.CreateClient();
        var token=await VerifiedAccount(client,"rollback-audit@example.com",TestCredential());
        Assert.Equal(HttpStatusCode.NoContent,(await Limited(client,token,HttpMethod.Put,"profile",new { FullName="Rollback" })).StatusCode);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("""
            CREATE FUNCTION Security.fail_test_onboarding_audit() RETURNS trigger LANGUAGE plpgsql AS $fixture$
            BEGIN
                IF EXISTS(SELECT 1 FROM Management.tenants WHERE id=NEW.tenant_id AND commercial_name='ROLLBACK-FAULT') THEN
                   RAISE EXCEPTION 'fixture rollback';
                END IF;
                RETURN NEW;
            END $fixture$;
            CREATE TRIGGER test_fail_onboarding_audit BEFORE INSERT ON Security.audit_logs
            FOR EACH ROW EXECUTE FUNCTION Security.fail_test_onboarding_audit();
            """);
        var data=new Business("ROLLBACK-FAULT","NIF","ROLLBACK-FAULT");
        try
        {
            using var failed=await Limited(client,token,HttpMethod.Post,"business",data);
            Assert.Equal(HttpStatusCode.InternalServerError,failed.StatusCode);
            Assert.Equal(0,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.customers WHERE tax_id='ROLLBACK-FAULT'"));
            Assert.Equal(0,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.tenants WHERE commercial_name='ROLLBACK-FAULT'"));
            Assert.Equal(0,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.tenant_users m JOIN Security.users u ON u.id=m.user_id WHERE u.email='rollback-audit@example.com'"));
        }
        finally
        {
            await c.ExecuteAsync("DROP TRIGGER test_fail_onboarding_audit ON Security.audit_logs; DROP FUNCTION Security.fail_test_onboarding_audit()");
        }
        Assert.Equal(HttpStatusCode.Created,(await Limited(client,token,HttpMethod.Post,"business",data)).StatusCode);
    }
    [Fact]
    public async Task PublicPlanCatalogExposesOnlyActivePlansWithoutTenantOrPlatformAccess()
    {
        await using var factory = Factory();
        using var anonymous = factory.CreateClient();
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("""
            INSERT INTO Management.subscription_plans(id,name,monthly_price,max_users,max_tenants,max_products,is_active)
            VALUES('catalog-visible','Plan visible',27.50,3,2,600,true),('catalog-hidden','Plan oculto',1.50,1,1,1,false)
            """);
        try
        {
            using var response = await anonymous.GetAsync("/api/public/plans");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore == true);
            using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var plans = json.RootElement.EnumerateArray().ToArray();
            Assert.DoesNotContain(plans, x => x.GetProperty("id").GetString() == "catalog-hidden");
            var visible = Assert.Single(plans, x => x.GetProperty("id").GetString() == "catalog-visible");
            Assert.Equal(27.50m, visible.GetProperty("monthlyPrice").GetDecimal());
            Assert.Equal(3, visible.GetProperty("maxUsers").GetInt32());
            Assert.Equal(2, visible.GetProperty("maxTenants").GetInt32());
            Assert.Equal(600, visible.GetProperty("maxProducts").GetInt32());
            Assert.All(plans, x => Assert.Equal(6, x.EnumerateObject().Count()));
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/platform/plans")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/tenant/subscription")).StatusCode);
            await c.ExecuteAsync("UPDATE Management.subscription_plans SET monthly_price=28.75 WHERE id='catalog-visible'");
            using var updated = await anonymous.GetAsync("/api/public/plans");
            using var latest = System.Text.Json.JsonDocument.Parse(await updated.Content.ReadAsStringAsync());
            Assert.Equal(28.75m, Assert.Single(latest.RootElement.EnumerateArray(), x => x.GetProperty("id").GetString() == "catalog-visible").GetProperty("monthlyPrice").GetDecimal());
        }
        finally { await c.ExecuteAsync("DELETE FROM Management.subscription_plans WHERE id IN ('catalog-visible','catalog-hidden')"); }
    }

    [Fact]
    public async Task BillingHolderCanRenewAfterExpiryButCannotAccessErpUntilManualApproval()
    {
        await using var factory=Factory();
        using var anonymous=factory.CreateClient();
        var email="billing-holder@example.com";var credential=TestCredential();
        await Register(anonymous,"BILLING-HOLDER",email,credential);
        using var holder=factory.CreateClient();
        var login=await Login(anonymous,email,credential);
        Assert.True(login.CanManageSubscription);
        Authenticate(holder,login);
        Assert.Equal(HttpStatusCode.OK,(await holder.GetAsync("/api/tenant/subscription")).StatusCode);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("UPDATE Management.customers SET trial_end_date=now()-interval '1 day' WHERE contact_email=@email",new { email });
        var expired=await Login(anonymous,email,credential);
        Assert.True(expired.IsBillingOnly);
        Authenticate(holder,expired);
        Assert.Equal(HttpStatusCode.OK,(await holder.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await holder.GetAsync("/api/tenant/admin/members")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await holder.PostAsJsonAsync("/api/tenant/subscription/requests",new { PlanId="basic" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await holder.PostAsJsonAsync("/api/tenant/subscription/requests",new { PlanId="premium" })).StatusCode);
        Assert.Equal("trial",await c.ExecuteScalarAsync<string>("SELECT plan_id FROM Management.customers WHERE contact_email=@email",new { email }));
        var id=await c.ExecuteScalarAsync<Guid>("SELECT q.id FROM Management.subscription_change_requests q JOIN Management.customers c ON c.id=q.customer_id WHERE c.contact_email=@email",new { email });
        var endpoint=$"/api/platform/subscription-requests/{id}";
        Assert.Equal(HttpStatusCode.Forbidden,(await holder.PutAsJsonAsync(endpoint,new { Approve=true,EndDate=DateTimeOffset.UtcNow.AddMonths(1) })).StatusCode);
        await c.ExecuteAsync("INSERT INTO Security.platform_admins(user_id) SELECT id FROM Security.users WHERE email=@email",new { email });
        using var platform=factory.CreateClient();
        var admin=(await (await anonymous.PostAsJsonAsync("/api/auth/login",new LoginRequest(email,credential))).Content.ReadFromJsonAsync<LoginResponse>())!;
        Authenticate(platform,admin);
        Assert.Equal(HttpStatusCode.OK,(await platform.GetAsync("/api/platform/subscription-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await platform.GetAsync("/api/tenant/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await platform.PutAsJsonAsync(endpoint,new { Approve=true,EndDate=DateTimeOffset.UtcNow.AddMonths(1) })).StatusCode);
        Assert.Equal("subscription_approved",mail.Messages[email].Purpose);
        Assert.Equal("basic",await c.ExecuteScalarAsync<string>("SELECT plan_id FROM Management.customers WHERE contact_email=@email",new { email }));
        Assert.Equal(HttpStatusCode.OK,(await holder.GetAsync("/api/tenant/admin/members")).StatusCode);
        Assert.Contains("APPROVED",await holder.GetStringAsync("/api/tenant/subscription"));
        Assert.Equal(HttpStatusCode.Conflict,(await platform.PutAsJsonAsync(endpoint,new { Approve=true,EndDate=DateTimeOffset.UtcNow.AddMonths(1) })).StatusCode);
    }

    [Fact]
    public async Task RegistrationAuthRefreshPermissionsIsolationAndRevocation()
    {
        await using var factory = Factory();
        using var anonymous = factory.CreateClient();
        string ca = TestCredential(), cb = TestCredential();
        await Register(anonymous, "API-A", "api-a@example.com", ca);
        await Register(anonymous, "API-B", "api-b@example.com", cb);
        using (var wrong = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest("api-a@example.com", TestCredential())))
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        var a = await Login(anonymous, "api-a@example.com", ca); var b = await Login(anonymous, "api-b@example.com", cb);
        using var clientA = factory.CreateClient(); Authenticate(clientA, a);
        Assert.Equal(HttpStatusCode.OK, (await clientA.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await clientA.GetAsync($"/api/tenant/roles/{a.Tenant!.RoleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await clientA.GetAsync($"/api/tenant/roles/{b.Tenant!.RoleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await clientA.GetAsync("/api/platform/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await clientA.PutAsJsonAsync($"/api/tenant/admin/roles/{b.Tenant!.RoleId}", new { Name = "Cross tenant", Permissions = Array.Empty<string>() })).StatusCode);
        using (var malicious = await clientA.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = "x@example.com", RoleId = b.Tenant.RoleId }))
            Assert.Equal(HttpStatusCode.NotFound, malicious.StatusCode);
        using var refreshed = await anonymous.PostAsJsonAsync("/api/auth/refresh", new { a.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        var next = await refreshed.Content.ReadFromJsonAsync<LoginResponse>(); Assert.NotNull(next);
        Assert.Equal(HttpStatusCode.Unauthorized, (await clientA.GetAsync("/api/auth/me")).StatusCode);
        Authenticate(clientA, next);
        Assert.Equal(HttpStatusCode.NoContent, (await clientA.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await clientA.GetAsync("/api/auth/me")).StatusCode);
        using var clientB = factory.CreateClient(); Authenticate(clientB, b);
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("UPDATE Security.users SET is_active=false WHERE email='api-b@example.com'");
        Assert.Equal(HttpStatusCode.Unauthorized, (await clientB.GetAsync("/api/tenant/roles")).StatusCode);
    }
    [Fact]
    public async Task PlatformAccessIsIndependentOfTenantOwnerAndCheckedOnEveryRequest()
    {
        await using var factory = Factory();
        using var anonymous = factory.CreateClient();
        const string endpoint = "/api/platform/access";
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(endpoint)).StatusCode);

        var email = "platform-access@example.com"; var credential = TestCredential();
        await Register(anonymous, "PLATFORM-ACCESS", email, credential);
        using var owner = factory.CreateClient();
        Authenticate(owner, await Login(anonymous, email, credential));

        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/tenant/admin/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(endpoint)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/platform/customers")).StatusCode);
        using (var attempt = await owner.PostAsJsonAsync("/api/tenant/admin/roles", new { Name = "Escalation", Permissions = new[] { "platform.admin" } }))
            Assert.Equal(HttpStatusCode.BadRequest, attempt.StatusCode);

        await using var c = new NpgsqlConnection(db.ConnectionString);
        Assert.False(await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.platform_admins a JOIN Security.users u ON u.id=a.user_id WHERE u.email=@email)", new { email }));
        await c.ExecuteAsync("INSERT INTO Security.platform_admins(user_id) SELECT id FROM Security.users WHERE email=@email", new { email });
        // Provisioning does not elevate an existing tenant-scoped session.
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(endpoint)).StatusCode);
        using var platform = factory.CreateClient();
        using var login = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var reply = await login.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.True(reply!.IsPlatformSession);
        Assert.Null(reply.Tenant);
        Authenticate(platform, reply);
        // Release administration is tenantless and reports are bound to authenticated identity.
        const string releaseApi="/api/client-releases/";
        var publication=new { Platform="windows", Channel="stable", Version="1.10.0", MinimumVersion="1.3.0", Notes="Test release" };
        Assert.Equal(HttpStatusCode.Unauthorized,(await anonymous.GetAsync(releaseApi+"overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await owner.GetAsync(releaseApi+"overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await owner.PostAsJsonAsync(releaseApi+"publish",publication)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await platform.PostAsJsonAsync(releaseApi+"publish",publication)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await platform.PostAsJsonAsync(releaseApi+"publish",publication)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await platform.PostAsJsonAsync(releaseApi+"publish",new { Platform="windows",Channel="qa",Version="1.10.0",MinimumVersion="1.3.0",Notes="Test" })).StatusCode);
        var report=new { Platform="windows",Channel="stable",Version="1.0.0" };
        using(var check=await owner.PostAsJsonAsync(releaseApi+"check",report))
        {
            Assert.Equal(HttpStatusCode.OK,check.StatusCode);
            var result=await check.Content.ReadFromJsonAsync<ClickGest.Shared.Distribution.ReleaseInfo>();
            Assert.Equal("1.10.0",result!.Version);
            Assert.Equal("0.0.0",result.MinimumVersion); // mandatory behavior is opt-in per deployment
        }
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(releaseApi+"check",report)).StatusCode);
        using(var overview=await platform.GetFromJsonAsync<System.Text.Json.JsonDocument>(releaseApi+"overview?platform=windows&channel=stable"))
        {
            Assert.Equal(1,overview!.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(1,overview.RootElement.GetProperty("usage")[0].GetProperty("users").GetInt32());
        }
        using(var qa=await owner.PostAsJsonAsync(releaseApi+"check",new { Platform="windows",Channel="qa",Version="1.0.0" }))
        {
            var result=await qa.Content.ReadFromJsonAsync<ClickGest.Shared.Distribution.ReleaseInfo>();
            Assert.Empty(result!.Version);
        }
        using (var access = await platform.GetAsync(endpoint))
        {
            Assert.Equal(HttpStatusCode.NoContent, access.StatusCode);
            Assert.True(access.Headers.CacheControl?.NoStore == true);
        }
        Assert.Equal(HttpStatusCode.OK, (await platform.GetAsync("/api/platform/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await owner.GetAsync("/api/platform/customers/page")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await platform.GetAsync("/api/tenant/admin/members/page")).StatusCode);
        using(var page=await platform.GetFromJsonAsync<System.Text.Json.JsonDocument>("/api/platform/customers/page?limit=1&search="+Uri.EscapeDataString(email)))
        {
            Assert.NotNull(page);
            Assert.Equal(1,page.RootElement.GetProperty("total").GetInt32());
            Assert.Equal(email,page.RootElement.GetProperty("rows")[0].GetProperty("contactEmail").GetString());
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.GetAsync("/api/tenant/admin/members")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await platform.GetAsync("/api/tenant/roles")).StatusCode);
        // The admin can explicitly choose ERP mode, but is then subject to tenant subscription.
        using var companyLogin = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential, CompanyAccess: true));
        var company = await companyLogin.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(company!.Tenant);
        Assert.False(company.IsPlatformSession);
        await c.ExecuteAsync("UPDATE Management.customers SET status_id='canceled' WHERE contact_email=@email", new { email });
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/tenant/admin/members")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await platform.GetAsync("/api/platform/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential, CompanyAccess: true))).StatusCode);
        // Tenantless preferences and rotation are also independent of subscription.
        Assert.Equal(HttpStatusCode.NoContent, (await platform.PutAsJsonAsync("/api/me/appearance/web", new { Mode = "dark" })).StatusCode);
        Assert.Contains("dark", await platform.GetStringAsync("/api/me/appearance/web"));
        Assert.Equal(HttpStatusCode.OK, (await platform.GetAsync("/api/auth/me")).StatusCode);
        using var rotated = await anonymous.PostAsJsonAsync("/api/auth/refresh", new { reply.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var refreshed = (await rotated.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.True(refreshed.IsPlatformSession);
        Assert.Null(refreshed.Tenant);
        Authenticate(platform, refreshed);
        Assert.Equal(HttpStatusCode.OK, (await platform.GetAsync("/api/platform/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await platform.PostAsync("/api/auth/logout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await platform.GetAsync(endpoint)).StatusCode);
        // New login still works after expiration and revocation immediately kills the platform session.
        var fresh = (await (await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential))).Content.ReadFromJsonAsync<LoginResponse>())!;
        Authenticate(platform, fresh);
        await c.ExecuteAsync("DELETE FROM Security.platform_admins WHERE user_id=(SELECT id FROM Security.users WHERE email=@email)", new { email });
        await c.ExecuteAsync("INSERT INTO Security.platform_admins(user_id) SELECT id FROM Security.users WHERE email=@email", new { email });
        Assert.Equal(HttpStatusCode.Unauthorized, (await platform.GetAsync(endpoint)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/auth/refresh", new { fresh.RefreshToken })).StatusCode);
        Assert.True(await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Security.platform_audit a JOIN Security.users u ON u.id=a.user_id WHERE u.email=@email AND a.action='session-login' AND a.customer_id IS NULL AND a.session_id IS NOT NULL)", new { email }));
    }

    [Fact]
    public async Task PlatformOperatorWithoutAnyTenantCanAuthenticate()
    {
        await using var factory = Factory();
        using var anonymous = factory.CreateClient();
        var email = "tenantless-operator@example.com";
        var credential = TestCredential();
        await VerifiedAccount(anonymous, email, credential);
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("INSERT INTO Security.platform_admins(user_id) SELECT id FROM Security.users WHERE email=@email", new { email });
        using var response = await anonymous.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reply = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.True(reply.IsPlatformSession);
        Assert.False(reply.RequiresOnboarding);
        Assert.Null(reply.Tenant);
        using var admin = factory.CreateClient();
        Authenticate(admin, reply);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/platform/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/tenant/admin/members")).StatusCode);
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.tenant_users tu JOIN Security.users u ON u.id=tu.user_id WHERE u.email=@email", new { email }));
    }

    [Fact]
    public async Task ProgressiveRegistrationRejectsUnverifiedAndSeparatesLimitedSession()
    {
        await using var factory = Factory(); using var client = factory.CreateClient();
        var email = "progressive@example.com"; var credential = TestCredential();
        Assert.Equal(HttpStatusCode.Gone, (await client.PostAsJsonAsync("/api/Customers", new { Ignored = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/registration/start", new { Email = email, Password = credential })).StatusCode);
        var code = mail.Messages[email].Code;
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/registration/verify", new { Email = email, Password = TestCredential(), Token = code })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/registration/verify", new { Email = email, Password = credential, Token = code })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/registration/verify", new { Email = email, Password = credential, Token = code })).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/registration/start", new { Email = email, Password = TestCredential() })).StatusCode);
        Assert.Equal("registration_exists", mail.Messages[email].Purpose);
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, credential)); var reply = await login.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(reply); Assert.True(reply.RequiresOnboarding); Assert.Null(reply.AccessToken); Assert.NotNull(reply.OnboardingToken);
        var token = reply.OnboardingToken!;
        using (var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"))
        { request.Headers.Authorization = new AuthenticationHeaderValue("Onboarding", token); Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode); }
        Assert.Equal(HttpStatusCode.OK, (await Limited(client, token, HttpMethod.Get, "profile")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Limited(client, token, HttpMethod.Post, "business", new Business("Test", "TIE", "TIE-TEST"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Limited(client, token, HttpMethod.Put, "profile", new { FullName = "Test User" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Limited(client, token, HttpMethod.Post, "business", new Business("Test", "TIE", "TIE-TEST"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Limited(client, token, HttpMethod.Get, "profile")).StatusCode);
        Assert.NotNull((await Login(client, email, credential)).Tenant);
    }

    [Fact]
    public async Task AppearanceIsAuthenticatedScopedAndSeparatedByPlatform()
    {
        await using var factory = Factory();
        using var anonymous = factory.CreateClient();
        const string endpoint = "/api/me/appearance/";
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(endpoint + "web")).StatusCode);
        var credential = TestCredential();
        await Register(anonymous, "THEME-A", "theme-a@example.com", credential);
        await Register(anonymous, "THEME-B", "theme-b@example.com", credential);
        using var a = factory.CreateClient(); Authenticate(a, await Login(anonymous, "theme-a@example.com", credential));
        using var b = factory.CreateClient(); Authenticate(b, await Login(anonymous, "theme-b@example.com", credential));
        Assert.Equal(HttpStatusCode.NoContent, (await a.PutAsJsonAsync(endpoint + "web", new { Mode = "dark" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PutAsJsonAsync(endpoint + "mobile", new { Mode = "light" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await a.PutAsJsonAsync(endpoint + "desktop", new { Mode = "system" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.PutAsJsonAsync(endpoint + "web", new { Mode = "unknown" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.GetAsync(endpoint + "tablet")).StatusCode);
        async Task<string?> Mode(HttpClient c, string platform)
        {
            using var response = await c.GetAsync(endpoint + platform); response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<Appearance>())?.Mode;
        }
        Assert.Equal("dark", await Mode(a, "web"));
        Assert.Equal("light", await Mode(a, "mobile"));
        Assert.Equal("system", await Mode(a, "desktop"));
        Assert.Null(await Mode(b, "web"));
        Assert.Equal(HttpStatusCode.NoContent, (await a.PutAsJsonAsync(endpoint + "web", new { Mode = "light" })).StatusCode);
        Assert.Equal("light", await Mode(a, "web"));
    }
    private sealed record Appearance(string? Mode);

    private sealed record InvitationSent(Guid Id, DateTimeOffset ExpiresAt);
    private sealed record CatalogRole(Guid Id, string Name, string? TemplateCode, string[] Permissions, int? MemberCount, bool? HasUsageHistory = null, DateTime? CreatedAt = null);
    private sealed record RoleCatalog(CatalogRole[] Roles);
    private sealed record ListedInvitation(Guid Id, string Email, Guid? RoleId, string Status, DateTimeOffset ExpiresAt);
    private sealed record InvitationPreview(string Email, string CompanyName, string RoleName, bool RequiresNewAccount, bool RequiresName);
    private static async Task<InvitationPreview> Preview(HttpClient client, string code)
    {
        using var response = await client.PostAsJsonAsync("/api/tenant/admin/invitations/preview", new { Token = code });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        var payload = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(code, payload, StringComparison.OrdinalIgnoreCase);
        return (await response.Content.ReadFromJsonAsync<InvitationPreview>())!;
    }

    private sealed record Acceptance(string Token, string Password, string FullName);
    [Fact]
    public async Task OwnershipTransferRequiresBothIdentitiesAndPreservesBilling()
    {
        await using var factory=Factory(); using var anon=factory.CreateClient();
        var ownerPassword=TestCredential();var recipientPassword=TestCredential();
        const string ownerEmail="transfer-owner@example.com", recipientEmail="transfer-recipient@example.com";
        await Register(anon,"TRANSFER-OWNER",ownerEmail,ownerPassword);
        using var owner=factory.CreateClient();using var recipient=factory.CreateClient();
        var initial=await Login(anon,ownerEmail,ownerPassword);Authenticate(owner,initial);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("UPDATE Management.customers SET plan_id='premium' WHERE contact_email=@ownerEmail",new { ownerEmail });
        var catalog=await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        var employee=Assert.Single(catalog!.Roles,r=>r.TemplateCode=="employee");
        var admin=Assert.Single(catalog.Roles,r=>r.TemplateCode=="administrator");
        var ownerRole=Assert.Single(catalog.Roles,r=>r.TemplateCode=="owner");
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync("/api/tenant/admin/invitations",new { Email=recipientEmail,RoleId=employee.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept",new { Token=mail.Messages[recipientEmail].Code,Password=recipientPassword,FullName="Transfer recipient" })).StatusCode);
        Authenticate(recipient,await Login(anon,recipientEmail,recipientPassword));
        var recipientId=await c.ExecuteScalarAsync<Guid>("SELECT id FROM Security.users WHERE email=@recipientEmail",new { recipientEmail });
        var ownerId=await c.ExecuteScalarAsync<Guid>("SELECT id FROM Security.users WHERE email=@ownerEmail",new { ownerEmail });
        const string path="/api/tenant/admin/ownership";
        Assert.Equal(HttpStatusCode.Forbidden,(await recipient.PostAsJsonAsync(path,new { UserId=ownerId,Password=recipientPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(path,new { UserId=recipientId,Password=TestCredential() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.PutAsJsonAsync($"/api/tenant/admin/members/{recipientId}/role",new { RoleId=ownerRole.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PostAsJsonAsync(path,new { UserId=recipientId,Password=ownerPassword })).StatusCode);
        var canceledCode=mail.Messages[recipientEmail].Code;
        var canceledId=await c.ExecuteScalarAsync<Guid>("SELECT id FROM Security.ownership_transfers WHERE recipient_id=@recipientId AND status='PENDING'",new { recipientId });
        Assert.Equal(HttpStatusCode.NoContent,(await recipient.DeleteAsync(path+"/"+canceledId)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await recipient.PostAsJsonAsync(path+"/accept",new { Token=canceledCode,Password=recipientPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PostAsJsonAsync(path,new { UserId=recipientId,Password=ownerPassword })).StatusCode);
        var expiredCode=mail.Messages[recipientEmail].Code;
        await c.ExecuteAsync("UPDATE Security.ownership_transfers SET expires_at=now()-interval '1 minute' WHERE recipient_id=@recipientId AND status='PENDING'",new { recipientId });
        Assert.Equal(HttpStatusCode.Conflict,(await recipient.PostAsJsonAsync(path+"/accept",new { Token=expiredCode,Password=recipientPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PostAsJsonAsync(path,new { UserId=recipientId,Password=ownerPassword })).StatusCode);
        var mailItem=mail.Messages[recipientEmail];Assert.Equal("ownership_transfer",mailItem.Purpose);
        var requestId=await c.ExecuteScalarAsync<Guid>("SELECT id FROM Security.ownership_transfers WHERE recipient_id=@recipientId AND status='PENDING'",new { recipientId });
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(path+"/accept",new { Token=mailItem.Code,Password=ownerPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await recipient.PostAsJsonAsync(path+"/accept",new { Token=mailItem.Code,Password=TestCredential() })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await recipient.PostAsJsonAsync(path+"/accept",new { Token=mailItem.Code,Password=recipientPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await owner.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await recipient.GetAsync("/api/auth/me")).StatusCode);
        var oldLogin=await Login(anon,ownerEmail,ownerPassword);var newLogin=await Login(anon,recipientEmail,recipientPassword);
        Assert.Equal(admin.Id,oldLogin.Tenant!.RoleId);Assert.Equal(ownerRole.Id,newLogin.Tenant!.RoleId);
        Assert.True(oldLogin.CanManageSubscription);Assert.False(newLogin.CanManageSubscription);
        Authenticate(owner,oldLogin);Authenticate(recipient,newLogin);
        Assert.Equal(HttpStatusCode.OK,(await owner.GetAsync("/api/tenant/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await recipient.GetAsync("/api/tenant/subscription")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await recipient.GetAsync("/api/platform/access")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await recipient.PostAsJsonAsync(path+"/accept",new { Token=mailItem.Code,Password=recipientPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await recipient.DeleteAsync($"/api/tenant/admin/members/{ownerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.DeleteAsync($"/api/tenant/admin/members/{recipientId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.PostAsJsonAsync("/api/tenant/admin/invitations",new { Email="transfer-admin-invite@example.com",RoleId=admin.Id })).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync("/api/tenant/admin/roles",new { Name="Consulta operativa",Permissions=new[]{"users.read"} })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await owner.GetAsync("/api/me/companies/current")).StatusCode);
        Assert.Equal("ACCEPTED",await c.ExecuteScalarAsync<string>("SELECT status FROM Security.ownership_transfers WHERE id=@requestId",new { requestId }));
        Assert.Equal(1,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.tenant_users WHERE tenant_id=@tenant AND role_id=@role",new { tenant=initial.Tenant!.Id,role=ownerRole.Id }));
        Assert.Equal(ownerId,await c.ExecuteScalarAsync<Guid>("SELECT billing_user_id FROM Management.customers WHERE contact_email=@ownerEmail",new { ownerEmail }));
    }

    [Fact]
    public async Task MultipleRolesCombinePermissionsAndPreventArchivingWhileInUse()
    {
        await using var factory = Factory(); using var anon = factory.CreateClient();
        var credential = TestCredential();
        await Register(anon, "MULTI-ROLES", "multi-roles-owner@example.com", credential);
        using var owner = factory.CreateClient(); Authenticate(owner, await Login(anon, "multi-roles-owner@example.com", credential));
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("UPDATE Management.customers SET plan_id='premium' WHERE contact_email='multi-roles-owner@example.com'");
        var catalog = (await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog"))!;
        var employee = Assert.Single(catalog.Roles, r => r.TemplateCode == "employee");
        var admin = Assert.Single(catalog.Roles, r => r.TemplateCode == "administrator");
        var ownerRole = Assert.Single(catalog.Roles, r => r.TemplateCode == "owner");
        async Task<Guid> Create(string name, string[] permissions)
        {
            using var response = await owner.PostAsJsonAsync("/api/tenant/admin/roles",new { Name=name, Permissions=permissions });
            Assert.Equal(HttpStatusCode.Created,response.StatusCode);
            return await response.Content.ReadFromJsonAsync<Guid>();
        }
        var teamRole = await Create("Consulta equipo", ["users.read","roles.read"]);
        var unused = await Create("Sin uso", ["roles.read"]);
        var unusedCopy = await Create("Copia de Sin uso", ["roles.read"]);
        var beforeUse = (await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog"))!;
        var copyRole = Assert.Single(beforeUse.Roles,r=>r.Id==unusedCopy);
        Assert.Equal(false,copyRole.HasUsageHistory);
        Assert.NotNull(copyRole.CreatedAt);
        Assert.Equal(await c.ExecuteScalarAsync<DateTime?>("SELECT created_at FROM Security.roles WHERE id=@Id",new { Id=unusedCopy }), copyRole.CreatedAt);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync($"/api/tenant/admin/roles/{unused}/state",new { IsActive=false })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync($"/api/tenant/admin/roles/{unused}",new { Name="Sin uso editado",Permissions=new[]{"roles.read"} })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.DeleteAsync($"/api/tenant/admin/roles/{unused}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.DeleteAsync($"/api/tenant/admin/roles/{unusedCopy}")).StatusCode);
        Assert.Equal(0,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.roles WHERE id IN (@unused,@unusedCopy)",new { unused,unusedCopy }));
        Assert.Equal(2,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.audit_logs WHERE entity_name='Role' AND action_id='DELETE' AND entity_id IN (@unused,@unusedCopy)",new { unused,unusedCopy }));
        Assert.Equal(HttpStatusCode.NotFound,(await owner.DeleteAsync($"/api/tenant/admin/roles/{ownerRole.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.DeleteAsync($"/api/tenant/admin/roles/{Guid.NewGuid()}")).StatusCode);
        var invitedOnly = await Create("Solo invitación", ["roles.read"]);
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync("/api/tenant/admin/invitations",new { Email="role-unused-invite@example.com",RoleId=invitedOnly })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.DeleteAsync($"/api/tenant/admin/roles/{invitedOnly}")).StatusCode);
        var invitedId = await c.ExecuteScalarAsync<Guid>("SELECT id FROM Security.user_invitations WHERE role_id=@invitedOnly",new { invitedOnly });
        Assert.Equal(HttpStatusCode.NoContent,(await owner.DeleteAsync($"/api/tenant/admin/invitations/{invitedId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.DeleteAsync($"/api/tenant/admin/roles/{invitedOnly}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync($"/api/tenant/admin/roles/{invitedOnly}/state",new { IsActive=false })).StatusCode);
        var catalogRole = await Create("Gestión catálogo", ["catalog.read","catalog.manage"]);
        var statePath = $"/api/tenant/admin/roles/{catalogRole}/state";
        const string email = "multi-roles-worker@example.com";
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync("/api/tenant/admin/invitations",new { Email=email,RoleId=teamRole })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PutAsJsonAsync($"/api/tenant/admin/roles/{teamRole}/state",new { IsActive=false })).StatusCode);
        var workerPassword = TestCredential();
        Assert.Equal(HttpStatusCode.NoContent,(await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept",new Acceptance(mail.Messages[email].Code,workerPassword,"Worker"))).StatusCode);
        using var worker = factory.CreateClient(); Authenticate(worker,await Login(anon,email,workerPassword));
        var userId = await c.ExecuteScalarAsync<Guid>("SELECT id FROM Security.users WHERE email=@email",new { email });
        var path = $"/api/tenant/admin/members/{userId}/roles";
        Assert.Equal(HttpStatusCode.Forbidden,(await worker.GetAsync("/api/tenant/catalog")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(path,new { PrimaryRoleId=teamRole, AdditionalRoleIds=new[]{ownerRole.Id} })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(path,new { PrimaryRoleId=admin.Id, AdditionalRoleIds=new[]{catalogRole} })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(path,new { PrimaryRoleId=teamRole, AdditionalRoleIds=new[]{catalogRole,catalogRole} })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(path,new { PrimaryRoleId=teamRole, AdditionalRoleIds=new[]{catalogRole} })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await worker.GetAsync("/api/auth/me")).StatusCode);
        Authenticate(worker,await Login(anon,email,workerPassword));
        Assert.Equal(HttpStatusCode.OK,(await worker.GetAsync("/api/tenant/admin/members")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await worker.GetAsync("/api/tenant/catalog")).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await worker.PostAsJsonAsync("/api/tenant/catalog/products",new { Name="Producto multirrol",UnitCode="kg",BasePrice=2m,TaxPercentage=4m })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await worker.PostAsJsonAsync("/api/tenant/admin/roles",new { Name="Escalada",Permissions=Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await worker.DeleteAsync($"/api/tenant/admin/roles/{catalogRole}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.DeleteAsync($"/api/tenant/admin/roles/{catalogRole}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.DeleteAsync($"/api/tenant/admin/roles/{teamRole}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await worker.GetAsync("/api/platform/customers")).StatusCode);
        Assert.Equal(1,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.tenant_users WHERE user_id=@userId",new { userId }));
        var updated = (await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog"))!;
        Assert.Equal(1,Assert.Single(updated.Roles,r=>r.Id==catalogRole).MemberCount);
        Assert.Equal(true,Assert.Single(updated.Roles,r=>r.Id==catalogRole).HasUsageHistory);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PutAsJsonAsync(statePath,new { IsActive=false })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync($"/api/tenant/admin/roles/{catalogRole}",new { Name="Gestión catálogo",Permissions=new[]{"catalog.read"} })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await worker.GetAsync("/api/auth/me")).StatusCode);
        Authenticate(worker,await Login(anon,email,workerPassword));
        Assert.Equal(HttpStatusCode.Forbidden,(await worker.PostAsJsonAsync("/api/tenant/catalog/products",new { Name="No permitido",UnitCode="kg",BasePrice=2m,TaxPercentage=4m })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(path,new { PrimaryRoleId=employee.Id,AdditionalRoleIds=Array.Empty<Guid>() })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.DeleteAsync($"/api/tenant/admin/roles/{catalogRole}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.DeleteAsync($"/api/tenant/admin/roles/{teamRole}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(statePath,new { IsActive=false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(path,new { PrimaryRoleId=employee.Id, AdditionalRoleIds=new[]{catalogRole} })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(statePath,new { IsActive=true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.PutAsJsonAsync($"/api/tenant/admin/roles/{ownerRole.Id}/state",new { IsActive=false })).StatusCode);
    }

    [Fact]
    public async Task OwnerInvitesMemberAndLimitedRoleCannotManage()
    {
        await using var factory = Factory(); using var anon = factory.CreateClient();
        var credential = TestCredential();
        await Register(anon, "API-INV", "api-inv@example.com", credential);
        var owner = await Login(anon, "api-inv@example.com", credential);
        using var client = factory.CreateClient(); Authenticate(client, owner);
        await using (var c = new NpgsqlConnection(db.ConnectionString))
            await c.ExecuteAsync("UPDATE Management.customers SET plan_id='premium' WHERE contact_email='api-inv@example.com'");
        using var created = await client.PostAsJsonAsync("/api/tenant/admin/roles", new { Name = "Viewer", Permissions = new[] { "roles.read", "users.read" } });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var roleId = await created.Content.ReadFromJsonAsync<Guid>();
        var catalog = await client.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        Assert.NotNull(catalog);
        var ownerRole = Assert.Single(catalog.Roles, r => r.TemplateCode == "owner");
        var admin = Assert.Single(catalog.Roles, r => r.TemplateCode == "administrator");
        Assert.Single(catalog.Roles, r => r.TemplateCode == "reader");
        var employee = Assert.Single(catalog.Roles, r => r.TemplateCode == "employee");
        Assert.Empty(employee.Permissions);
        Assert.Contains("users.manage", admin.Permissions);
        Assert.Equal(1, ownerRole.MemberCount);
        Assert.Equal(0, admin.MemberCount);
        Assert.Equal(0, Assert.Single(catalog.Roles,r=>r.Id==roleId).MemberCount);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/tenant/admin/roles/{ownerRole.Id}", new { Name = "Changed", Permissions = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/tenant/admin/roles/{admin.Id}", new { Name = "Changed", Permissions = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/tenant/admin/roles", new { Name = "Escalation", Permissions = new[] { "users.manage" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/tenant/admin/roles", new { Name = " viewer ", Permissions = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = "owner-invite@example.com", RoleId = ownerRole.Id })).StatusCode);
        using var invited = await client.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = "viewer@example.com", RoleId = roleId });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        var payload = await invited.Content.ReadAsStringAsync();
        Assert.DoesNotContain("token", payload, StringComparison.OrdinalIgnoreCase);
        var sent = System.Text.Json.JsonSerializer.Deserialize<InvitationSent>(payload, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.NotNull(sent);
        var code = mail.Messages["viewer@example.com"];
        Assert.Equal("invitation", code.Purpose);
        using var listed = await client.GetAsync("/api/tenant/admin/invitations");
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        var invitations = await listed.Content.ReadFromJsonAsync<ListedInvitation[]>();
        Assert.NotNull(invitations);
        var item = Assert.Single(invitations, x => x.Email == "viewer@example.com");
        Assert.Equal(roleId, item.RoleId);
        using(var page=await client.GetFromJsonAsync<System.Text.Json.JsonDocument>("/api/tenant/admin/invitations/page?limit=1"))
        {
            Assert.NotNull(page);
            Assert.Equal(1,page.RootElement.GetProperty("rows").GetArrayLength());
            Assert.True(page.RootElement.GetProperty("total").GetInt32()>=1);
            Assert.True(page.RootElement.GetProperty("overall").GetInt32()>=1);
        }
        Assert.Equal(HttpStatusCode.BadRequest,(await client.GetAsync("/api/tenant/admin/invitations/page?limit=101")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("/api/platform/customers/page")).StatusCode);
        Assert.Equal(sent.Id, item.Id);
        using var duplicate = await client.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = " VIEWER@example.com ", RoleId = employee.Id });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Contains("invitation_already_pending", await duplicate.Content.ReadAsStringAsync());
        Assert.Equal(code.Code, mail.Messages["viewer@example.com"].Code);
        Assert.Equal("PENDING", item.Status);
        Assert.Equal(0, Assert.Single((await client.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog"))!.Roles,r=>r.Id==roleId).MemberCount);
        Assert.Equal(TimeSpan.Zero, item.ExpiresAt.Offset);
        Assert.True(item.ExpiresAt > DateTimeOffset.UtcNow);
        var preview = await Preview(anon, code.Code);
        Assert.Equal("viewer@example.com", preview.Email);
        Assert.Equal("API-INV", preview.CompanyName);
        Assert.Equal("Viewer", preview.RoleName);
        Assert.True(preview.RequiresNewAccount);
        Assert.True(preview.RequiresName);
        using var unknown = await anon.PostAsJsonAsync("/api/tenant/admin/invitations/preview", new { Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)) });
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.DoesNotContain("viewer@example.com", await unknown.Content.ReadAsStringAsync());
        var newCredential = TestCredential(); var acceptance = new Acceptance(code.Code, newCredential, "Viewer");
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept", acceptance)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept", acceptance)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/preview", new { Token = code.Code })).StatusCode);
        var viewer = await Login(anon, "viewer@example.com", newCredential);
        using var existingMember = await client.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = " VIEWER@example.com ", RoleId = employee.Id });
        Assert.Equal(HttpStatusCode.Conflict, existingMember.StatusCode);
        Assert.Contains("invitation_already_member", await existingMember.Content.ReadAsStringAsync());
        Assert.Equal(code.Code, mail.Messages["viewer@example.com"].Code);
        Assert.Equal(roleId, viewer.Tenant!.RoleId);
        using(var page=await client.GetFromJsonAsync<System.Text.Json.JsonDocument>("/api/tenant/admin/members/page?search=viewer%40example.com&limit=1"))
        {
            Assert.NotNull(page);
            Assert.Equal(1,page.RootElement.GetProperty("total").GetInt32());
            Assert.Equal("viewer@example.com",page.RootElement.GetProperty("rows")[0].GetProperty("email").GetString());
            Assert.True(page.RootElement.GetProperty("overall").GetInt32()>=2);
        }
        using(var first=await client.GetFromJsonAsync<System.Text.Json.JsonDocument>("/api/tenant/admin/members/page?limit=1"))
        using(var second=await client.GetFromJsonAsync<System.Text.Json.JsonDocument>("/api/tenant/admin/members/page?offset=1&limit=1"))
        {
            Assert.NotNull(first);Assert.NotNull(second);
            Assert.Equal(first.RootElement.GetProperty("total").GetInt32(),second.RootElement.GetProperty("total").GetInt32());
            Assert.NotEqual(first.RootElement.GetProperty("rows")[0].GetProperty("userId").GetGuid(),second.RootElement.GetProperty("rows")[0].GetProperty("userId").GetGuid());
        }
        using(var page=await client.GetFromJsonAsync<System.Text.Json.JsonDocument>("/api/tenant/admin/members/page?offset=1&search=viewer%40example.com&limit=1"))
        {
            Assert.NotNull(page);
            Assert.Empty(page.RootElement.GetProperty("rows").EnumerateArray());
            Assert.Equal(1,page.RootElement.GetProperty("total").GetInt32());
        }
        Assert.Single((await client.GetFromJsonAsync<ListedInvitation[]>("/api/tenant/admin/invitations"))!, i => i.Email == "viewer@example.com");
        using var limited = factory.CreateClient(); Authenticate(limited, viewer);
        var counted=await limited.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        Assert.Equal(1, Assert.Single(counted!.Roles,r=>r.Id==roleId).MemberCount);
        Assert.Equal(HttpStatusCode.OK, (await limited.GetAsync("/api/tenant/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await limited.PostAsJsonAsync("/api/tenant/admin/roles", new { Name = "Escalate", Permissions = new[] { "roles.manage" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await limited.GetAsync("/api/platform/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"/api/tenant/admin/roles/{roleId}", new { Name = "Viewer", Permissions = new[] { "roles.read" } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await limited.GetAsync("/api/auth/me")).StatusCode);
        var renewedViewer = await Login(anon, "viewer@example.com", newCredential);
        Authenticate(limited, renewedViewer);
        var readOnlyCatalog=await limited.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        Assert.All(readOnlyCatalog!.Roles, r=>{ Assert.Null(r.MemberCount); Assert.Null(r.HasUsageHistory); });
        Assert.Equal(HttpStatusCode.Forbidden, (await limited.GetAsync("/api/tenant/admin/members")).StatusCode);
        // An existing authenticated account can join via a standard role without creating a custom role.
        var existingCredential = TestCredential();
        await VerifiedAccount(anon, "existing-invite@example.com", existingCredential);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = "existing-invite@example.com", RoleId = employee.Id })).StatusCode);
        var existingCode = mail.Messages["existing-invite@example.com"].Code;
        var existingPreview = await Preview(anon, existingCode);
        Assert.False(existingPreview.RequiresNewAccount);
        Assert.True(existingPreview.RequiresName);
        Assert.Equal("CG:Employee", existingPreview.RoleName);
        Assert.Equal(HttpStatusCode.BadRequest, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept", new Acceptance(existingCode, TestCredential(), "Incorrect"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept", new Acceptance(existingCode, existingCredential, "Existing employee"))).StatusCode);
        Assert.Equal(employee.Id, (await Login(anon, "existing-invite@example.com", existingCredential)).Tenant!.RoleId);
        mail.FailInvitations = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = "failed-invite@example.com", RoleId = employee.Id })).StatusCode);
        var afterFailure = await client.GetFromJsonAsync<ListedInvitation[]>("/api/tenant/admin/invitations");
        Assert.Equal("CANCELED", Assert.Single(afterFailure!, i => i.Email == "failed-invite@example.com").Status);
    }
    [Fact]
    public async Task InvitationPreviewAndSessionAcceptanceAreBoundToRecipient()
    {
        await using var factory = Factory();
        using var anon = factory.CreateClient();
        var ownerPassword = TestCredential();
        var otherPassword = TestCredential();
        await Register(anon, "INV-SESSION-A", "inv-session-a@example.com", ownerPassword);
        await Register(anon, "INV-SESSION-B", "inv-session-b@example.com", otherPassword);
        using var owner = factory.CreateClient();
        using var recipient = factory.CreateClient();
        Authenticate(owner, await Login(anon, "inv-session-a@example.com", ownerPassword));
        Authenticate(recipient, await Login(anon, "inv-session-b@example.com", otherPassword));
        await using var c = new NpgsqlConnection(db.ConnectionString);
        await c.ExecuteAsync("UPDATE Management.customers SET plan_id='premium' WHERE contact_email='inv-session-a@example.com'");
        var catalog = await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        var employee = Assert.Single(catalog!.Roles, r => r.TemplateCode == "employee");
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = "inv-session-b@example.com", RoleId = employee.Id })).StatusCode);
        var code = mail.Messages["inv-session-b@example.com"].Code;
        var preview = await Preview(anon, code);
        Assert.False(preview.RequiresNewAccount);
        Assert.False(preview.RequiresName);
        var body = new { Token = code };
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/accept-session", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/tenant/admin/invitations/accept-session", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await recipient.PostAsJsonAsync("/api/tenant/admin/invitations/accept-session", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/preview", body)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await recipient.PostAsJsonAsync("/api/tenant/admin/invitations/accept-session", body)).StatusCode);
        Assert.Equal(2, await c.ExecuteScalarAsync<int>("""
            SELECT count(*)::int FROM Security.tenant_users tu JOIN Security.users u ON u.id=tu.user_id WHERE u.email='inv-session-b@example.com'
            """));
        // The same recipient can have a live invitation from each unrelated tenant.
        await c.ExecuteAsync("UPDATE Management.customers SET plan_id='premium' WHERE contact_email='inv-session-b@example.com'");
        var otherCatalog = await recipient.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        var otherEmployee = Assert.Single(otherCatalog!.Roles, r => r.TemplateCode == "employee");
        Assert.Equal(0, otherEmployee.MemberCount);
        var updatedCatalog=await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        Assert.Equal(1, Assert.Single(updatedCatalog!.Roles,r=>r.Id==employee.Id).MemberCount);
        const string sharedEmail = "inv-shared@example.com";
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = sharedEmail, RoleId = employee.Id })).StatusCode);
        var firstLink = mail.Messages[sharedEmail].Code;
        Assert.Equal(HttpStatusCode.Created, (await recipient.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = sharedEmail, RoleId = otherEmployee.Id })).StatusCode);
        var secondLink = mail.Messages[sharedEmail].Code;
        Assert.NotEqual(firstLink, secondLink);
        Assert.Equal("INV-SESSION-A", (await Preview(anon, firstLink)).CompanyName);
        Assert.Equal("INV-SESSION-B", (await Preview(anon, secondLink)).CompanyName);
        Assert.Equal(2, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.user_invitations WHERE email=@email AND status_id='PENDING'", new { email = sharedEmail }));

        // Expired, canceled and legacy shared codes cannot reveal account metadata.
        foreach (var state in new[] { "expired", "canceled", "legacy" })
        {
            var email = $"inv-{state}@example.com";
            Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = email, RoleId = employee.Id })).StatusCode);
            if (state == "expired") await c.ExecuteAsync("UPDATE Security.user_invitations SET created_at=now()-interval '2 days',expires_at=now()-interval '1 minute' WHERE email=@email", new { email });
            if (state == "canceled") await c.ExecuteAsync("UPDATE Security.user_invitations SET status_id='CANCELED' WHERE email=@email", new { email });
            if (state == "legacy") await c.ExecuteAsync("UPDATE Security.user_invitations SET delivered_by_email=false WHERE email=@email", new { email });
            var oldLink = mail.Messages[email].Code;
            Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsJsonAsync("/api/tenant/admin/invitations/preview", new { Token = oldLink })).StatusCode);
            if (state is "expired" or "canceled")
            {
                Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/tenant/admin/invitations", new { Email = email, RoleId = employee.Id })).StatusCode);
                Assert.NotEqual(oldLink, mail.Messages[email].Code);
            }
        }
    }

    [Fact]
    public async Task InvitationCapacityIsCheckedBeforeMailAndValidLinksCanBeRetried()
    {
        await using var factory = Factory();
        using var anon = factory.CreateClient();
        var ownerPassword = TestCredential();
        await Register(anon, "INV-CAPACITY", "inv-capacity@example.com", ownerPassword);
        using var owner = factory.CreateClient();
        var login = await Login(anon, "inv-capacity@example.com", ownerPassword);
        Authenticate(owner, login);
        var catalog = await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        var employee = Assert.Single(catalog!.Roles, r => r.TemplateCode == "employee");
        const string endpoint = "/api/tenant/admin/invitations";
        const string email = "capacity-recipient@example.com";
        var body = new { Email = email, RoleId = employee.Id };
        await using var c = new NpgsqlConnection(db.ConnectionString);
        Assert.Equal("trial", await c.ExecuteScalarAsync<string>("SELECT plan_id FROM Management.customers WHERE contact_email='inv-capacity@example.com'"));

        using var full = await owner.PostAsJsonAsync(endpoint, body);
        Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
        Assert.Contains("invitation_capacity_reached", await full.Content.ReadAsStringAsync());
        Assert.False(mail.Messages.ContainsKey(email));
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.user_invitations WHERE email=@email", new { email }));

        await c.ExecuteAsync("UPDATE Management.customers SET plan_id='basic' WHERE contact_email='inv-capacity@example.com'");
        // The last available seat is reserved atomically even if requests arrive together.
        var bodies = new[] { body, new { Email = "capacity-other@example.com", RoleId = employee.Id } };
        var results = await Task.WhenAll(bodies.Select(b => owner.PostAsJsonAsync(endpoint, b)));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        var winner = results[0].StatusCode == HttpStatusCode.Created ? 0 : 1;
        var issued = (await results[winner].Content.ReadFromJsonAsync<InvitationSent>())!;
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{endpoint}/{issued.Id}")).StatusCode);
        foreach (var result in results) result.Dispose();

        // Cancellation releases the reservation and permits another invitation.
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync(endpoint, body)).StatusCode);
        var code = mail.Messages[email].Code;
        var token = new { Token = code };
        Assert.True((await Preview(anon, code)).RequiresNewAccount);

        // A plan change after delivery does not invalidate or consume the token.
        await c.ExecuteAsync("UPDATE Management.customers SET plan_id='trial' WHERE contact_email='inv-capacity@example.com'");
        using var blocked = await anon.PostAsJsonAsync(endpoint + "/preview", token);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.True(blocked.Headers.CacheControl?.NoStore == true);
        var problem = await blocked.Content.ReadAsStringAsync();
        Assert.Contains("invitation_capacity_reached", problem);
        Assert.DoesNotContain(email, problem);
        Assert.DoesNotContain(code, problem);
        var acceptance = new Acceptance(code, TestCredential(), "Capacity recipient");
        Assert.Equal(HttpStatusCode.Conflict, (await anon.PostAsJsonAsync(endpoint + "/accept", acceptance)).StatusCode);
        Assert.Equal(0, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.users WHERE email=@email", new { email }));
        Assert.Equal("PENDING", await c.ExecuteScalarAsync<string>("SELECT status_id FROM Security.user_invitations WHERE email=@email ORDER BY created_at DESC LIMIT 1", new { email }));

        await c.ExecuteAsync("UPDATE Management.customers SET plan_id='basic',trial_end_date=now()-interval '1 minute' WHERE contact_email='inv-capacity@example.com'");
        using var inactive = await anon.PostAsJsonAsync(endpoint + "/preview", token);
        Assert.Equal(HttpStatusCode.Conflict, inactive.StatusCode);
        Assert.Contains("invitation_subscription_unavailable", await inactive.Content.ReadAsStringAsync());
        await c.ExecuteAsync("UPDATE Management.customers SET trial_end_date=now()+interval '1 day' WHERE contact_email='inv-capacity@example.com'");

        Assert.True((await Preview(anon, code)).RequiresNewAccount);
        Assert.Equal(HttpStatusCode.NoContent, (await anon.PostAsJsonAsync(endpoint + "/accept", acceptance)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anon.PostAsJsonAsync(endpoint + "/preview", token)).StatusCode);
    }

    [Fact]
    public async Task DuplicateOnboardingDoesNotLeaveOrphans()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var credential = TestCredential();
        var token = await VerifiedAccount(client, "race@example.com", credential);
        Assert.Equal(HttpStatusCode.NoContent, (await Limited(client, token, HttpMethod.Put, "profile", new { FullName = "Race" })).StatusCode);
        var body = new Business("Race", "NIF", "RACE");
        var requests = await Task.WhenAll(Limited(client, token, HttpMethod.Post, "business", body), Limited(client, token, HttpMethod.Post, "business", body));
        Assert.Single(requests, x => x.StatusCode == HttpStatusCode.Created);
        Assert.Contains(requests, x => x.StatusCode == HttpStatusCode.Unauthorized);
        await using var c = new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.customers WHERE tax_id='RACE'"));
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.users WHERE email='race@example.com'"));
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.tenants t JOIN Management.customers c ON t.customer_id=c.id WHERE c.tax_id='RACE'"));
        foreach (var r in requests) r.Dispose();
    }

    [Fact]
    public async Task OnboardingAuditUsesPersistedIdentifiersAndNeverSerializesCredentials()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        var credential = TestCredential();
        await Register(client, "AUDIT-UUID", "audit-uuid@example.com", credential);
        await using var c = new NpgsqlConnection(db.ConnectionString);
        var ids = await c.QuerySingleAsync<(Guid Customer, Guid Tenant, Guid User, Guid Role, string PasswordHash)>("""
            SELECT customer.id, t.id, u.id, r.id, u.password_hash
            FROM Management.customers customer
            JOIN Management.tenants t ON t.customer_id=customer.id
            JOIN Security.tenant_users tu ON tu.tenant_id=t.id
            JOIN Security.users u ON u.id=tu.user_id
            JOIN Security.roles r ON r.id=tu.role_id AND r.tenant_id=t.id
            WHERE customer.contact_email='audit-uuid@example.com'
            """);
        var rows = (await c.QueryAsync<(string EntityName, Guid EntityId, Guid UserId, string Json)>("""
            SELECT entity_name,entity_id,user_id,new_values::text
            FROM Security.audit_logs WHERE tenant_id=@Tenant
            """, new { ids.Tenant })).ToList();
        Assert.Equal(5, rows.Count);
        var expected = new Dictionary<string, Guid>
        {
            ["Customer"] = ids.Customer,
            ["Tenant"] = ids.Tenant,
            ["User"] = ids.User,
            ["Role"] = ids.Role,
            ["TenantUser"] = ids.User
        };
        foreach (var row in rows)
        {
            Assert.Equal(expected[row.EntityName], row.EntityId);
            Assert.Equal(ids.User, row.UserId);
            Assert.DoesNotContain(credential, row.Json);
            Assert.DoesNotContain(ids.PasswordHash, row.Json);
            Assert.DoesNotContain("PasswordHash", row.Json, StringComparison.OrdinalIgnoreCase);
            using var json = System.Text.Json.JsonDocument.Parse(row.Json);
            if (row.EntityName == "TenantUser")
            {
                Assert.Equal(ids.Tenant, json.RootElement.GetProperty("TenantId").GetGuid());
                Assert.Equal(ids.User, json.RootElement.GetProperty("UserId").GetGuid());
                Assert.Equal(ids.Role, json.RootElement.GetProperty("RoleId").GetGuid());
            }
            else Assert.Equal(row.EntityId, json.RootElement.GetProperty("Id").GetGuid());
        }
    }

    [Fact]
    public async Task CatalogIsTenantScopedVersionedAndEnforcesCapacity()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"CATALOG-A","catalog-a@example.com",credential);
        await Register(anon,"CATALOG-B","catalog-b@example.com",credential);
        using var owner=factory.CreateClient();using var other=factory.CreateClient();
        var a=await Login(anon,"catalog-a@example.com",credential);
        var b=await Login(anon,"catalog-b@example.com",credential);
        Authenticate(owner,a);Authenticate(other,b);
        const string root="/api/tenant/catalog";
        using(var unauth=await anon.GetAsync(root)) Assert.Equal(HttpStatusCode.Unauthorized,unauth.StatusCode);
        var roleCatalog=await owner.GetFromJsonAsync<RoleCatalog>("/api/tenant/admin/role-catalog");
        Assert.Contains("catalog.manage",Assert.Single(roleCatalog!.Roles,x=>x.TemplateCode=="owner").Permissions);
        Assert.Contains("catalog.read",Assert.Single(roleCatalog.Roles,x=>x.TemplateCode=="administrator").Permissions);
        Assert.DoesNotContain("catalog.read",Assert.Single(roleCatalog.Roles,x=>x.TemplateCode=="employee").Permissions);
        using var catResponse=await owner.PostAsJsonAsync(root+"/categories",new {Name="Bebidas"});
        Assert.Equal(HttpStatusCode.Created,catResponse.StatusCode);
        var cat=(await catResponse.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        using var duplicateCategory=await owner.PostAsJsonAsync(root+"/categories",new {Name=" bebidas "});
        Assert.Equal(HttpStatusCode.Conflict,duplicateCategory.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PutAsJsonAsync(root+"/categories/"+cat,new {Name="Ajena",IsActive=true,Version=1L})).StatusCode);

        object Product(string sku,Guid? categoryId=null,long version=0,bool active=true)=>new {Name="Agua",Sku=sku,CategoryId=categoryId,UnitCode="unit",BasePrice=1.25m,TaxPercentage=10,IsActive=active,Version=version};
        Assert.Equal(HttpStatusCode.BadRequest,(await other.PostAsJsonAsync(root+"/products",Product("A-01",cat))).StatusCode);
        using var created=await owner.PostAsJsonAsync(root+"/products",Product(" A-01 ",cat));
        Assert.Equal(HttpStatusCode.Created,created.StatusCode);
        var product=(await created.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/products",Product("a-01",cat))).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await other.PostAsJsonAsync(root+"/products",Product("A-01"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PutAsJsonAsync(root+"/products/"+product,Product("x",version:1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PutAsJsonAsync(root+"/categories/"+cat,new {Name="Bebidas",IsActive=false,Version=1L})).StatusCode);
        using var read=await owner.GetAsync(root+"?search=a-01&state=active");
        Assert.Equal(HttpStatusCode.OK,read.StatusCode);
        Assert.True(read.Headers.CacheControl?.NoStore==true);
        var page=await read.Content.ReadFromJsonAsync<CatalogTestPage>(); Assert.NotNull(page);
        Assert.Equal(1,page.Used);Assert.Equal(1,page.Total);
        Assert.Equal(product,Assert.Single(page.Products).Id);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+product,Product("A-01",cat,1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PutAsJsonAsync(root+"/products/"+product,Product("A-01",cat,1))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+product+"/state",new {IsActive=false,Version=2L})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/categories/"+cat,new {Name="Bebidas",IsActive=false,Version=1L})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(root+"/products/"+product+"/state",new {IsActive=true,Version=3L})).StatusCode);
        // Cap the effective plan to one remaining slot (archived product still counts).
        // A temporary plan avoids changing seeded plan limits shared by other tests.
        var plan="cat-"+Guid.NewGuid().ToString("N")[..12];
        await using(var c=new NpgsqlConnection(db.ConnectionString))
        {
            await c.ExecuteAsync("""
                INSERT INTO Management.subscription_plans(id,name,max_users,max_tenants,max_products,monthly_price)
                VALUES(@plan,'Catalog test',5,1,2,0);
                UPDATE Management.customers SET plan_id=@plan WHERE id=(SELECT customer_id FROM Management.tenants WHERE id=@tenant);
                """,new {plan,tenant=a.Tenant!.Id});
        }
        var attempts=await Task.WhenAll(owner.PostAsJsonAsync(root+"/products",Product("second-1")),owner.PostAsJsonAsync(root+"/products",Product("second-2")));
        Assert.Single(attempts,x=>x.StatusCode==HttpStatusCode.Created);
        Assert.Single(attempts,x=>x.StatusCode==HttpStatusCode.Conflict);
        foreach(var response in attempts) response.Dispose();
        var capped=await owner.GetFromJsonAsync<CatalogTestPage>(root);Assert.Equal(2,capped!.Used);Assert.Equal(2,capped.Limit);
        // Membership in the same tenant with a non-catalog role cannot read/write the API.
        var employee=Assert.Single(roleCatalog.Roles,x=>x.TemplateCode=="employee");
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync("/api/tenant/admin/invitations",new {Email="catalog-b@example.com",RoleId=employee.Id})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await other.PostAsJsonAsync("/api/tenant/admin/invitations/accept-session",new {Token=mail.Messages["catalog-b@example.com"].Code})).StatusCode);
        using var login=await anon.PostAsJsonAsync("/api/auth/login",new LoginRequest("catalog-b@example.com",credential,a.Tenant!.Id,true));
        Assert.Equal(HttpStatusCode.OK,login.StatusCode);
        using var employeeClient=factory.CreateClient();Authenticate(employeeClient,(await login.Content.ReadFromJsonAsync<LoginResponse>())!);
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.GetAsync(root)).StatusCode);
        const string dash="/api/tenant/operations/dashboard";
        var date=DateTime.UtcNow.ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.GetAsync(dash+$"?from={date}&to={date}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.GetAsync(dash+$"/orders?from={date}&to={date}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.GetAsync(dash+"/inventory")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.GetAsync($"/api/tenant/operations/reports/products?from={date}&to={date}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.GetAsync($"/api/tenant/operations/reports/payments?from={date}&to={date}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.GetAsync("/api/tenant/operations/documents/with-collections")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await employeeClient.PostAsJsonAsync(root+"/products",Product("forbidden"))).StatusCode);
        await using var dbCheck=new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(1,await dbCheck.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Security.audit_logs WHERE tenant_id=@tenant AND entity_id=@product AND action_id='CREATE'",new {tenant=a.Tenant.Id,product}));
    }

    [Fact]
    public async Task CatalogAllowsOptionalSkuWithoutLosingUniquenessOrSearchByName()
    {
        await using var factory=Factory(); using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"CATALOG-NOSKU","catalog-nosku@example.com",credential);
        using var owner=factory.CreateClient();
        var login=await Login(anon,"catalog-nosku@example.com",credential);
        Authenticate(owner,login);
        const string root="/api/tenant/catalog";
        object Product(string? sku,long version=0)=>new { Name="Tomate fresco",Sku=sku,UnitCode="kg",BasePrice=2.50m,TaxPercentage=4,Version=version };
        using var omitted=await owner.PostAsJsonAsync(root+"/products",new {Name="Tomate cherry",UnitCode="kg",BasePrice=2.50m,TaxPercentage=4});
        Assert.Equal(HttpStatusCode.Created,omitted.StatusCode);
        using var blank=await owner.PostAsJsonAsync(root+"/products",Product(" \t "));
        Assert.Equal(HttpStatusCode.Created,blank.StatusCode);
        var id=(await blank.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        using var explicitNull=await owner.PostAsJsonAsync(root+"/products",Product(null));
        Assert.Equal(HttpStatusCode.Created,explicitNull.StatusCode);
        var list=await owner.GetFromJsonAsync<CatalogTestPage>(root+"?search=tomate");
        Assert.Equal(3,list!.Total);
        Assert.All(list.Products,p=>Assert.Null(p.Sku));
        // Direct jumps keep the same stable filter and total, not only sequential navigation.
        var lastPage=(await owner.GetFromJsonAsync<CatalogTestPage>(root+"?search=tomate&limit=1&offset=2"))!;
        Assert.Equal(3,lastPage.Total);
        Assert.Equal(list.Products[2].Id,Assert.Single(lastPage.Products).Id);
        var firstPage=(await owner.GetFromJsonAsync<CatalogTestPage>(root+"?search=tomate&limit=2&offset=0"))!;
        Assert.Equal(3,firstPage.Total);
        Assert.Equal(list.Products.Take(2).Select(p=>p.Id).ToArray(),firstPage.Products.Select(p=>p.Id).ToArray());
        var emptyPage=(await owner.GetFromJsonAsync<CatalogTestPage>(root+"?search=tomate&limit=1&offset=3"))!;
        Assert.Equal(3,emptyPage.Total);Assert.Empty(emptyPage.Products);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(root+"?limit=101")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id,Product(" TOM-1 ",1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/products",Product("tom-1"))).StatusCode);
        var bySku=await owner.GetFromJsonAsync<CatalogTestPage>(root+"?search=tom-1");
        Assert.Equal("TOM-1",Assert.Single(bySku!.Products).Sku);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id,Product(null,2))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id+"/state",new {IsActive=false,Version=3L})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id+"/state",new {IsActive=true,Version=4L})).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync(root+"/products",Product("tom-1"))).StatusCode);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(3,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products WHERE tenant_id=@tenant AND sku IS NULL",new {tenant=login.Tenant!.Id}));
    }

    [Fact]
    public async Task CatalogPersistsDecimalTaxRatesWithoutRounding()
    {
        await using var factory=Factory(); using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"CATALOG-TAX","catalog-tax@example.com",credential);
        using var owner=factory.CreateClient();
        var login=await Login(anon,"catalog-tax@example.com",credential);
        Authenticate(owner,login);
        const string root="/api/tenant/catalog";
        object Product(decimal? tax,long version=0)=>new {Name="Producto decimal",UnitCode="unit",BasePrice=2.50m,TaxPercentage=tax,Version=version};
        using var created=await owner.PostAsJsonAsync(root+"/products",Product(5.25m));
        Assert.Equal(HttpStatusCode.Created,created.StatusCode);
        var id=(await created.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        var list=await owner.GetFromJsonAsync<CatalogTestPage>(root);
        Assert.Equal(5.25m,Assert.Single(list!.Products).TaxPercentage);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(root+"/products/"+id,Product(5.251m,1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(root+"/products/"+id,Product(null,1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(root+"/products/"+id,Product(100.01m,1))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id,Product(21.75m,1))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id+"/state",new {IsActive=false,Version=2L})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id+"/state",new {IsActive=true,Version=3L})).StatusCode);
        var updated=await owner.GetFromJsonAsync<CatalogTestPage>(root);
        Assert.Equal(21.75m,Assert.Single(updated!.Products).TaxPercentage);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(21.75m,await c.ExecuteScalarAsync<decimal>("SELECT tax_percentage FROM Management.products WHERE tenant_id=@tenant AND id=@id",new {tenant=login.Tenant!.Id,id}));
    }

    [Fact]
    public async Task PresentationsShareStockAndRespectTenantBarcodeAndVersion()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"PRESENT-A","present-a@example.com",credential);
        await Register(anon,"PRESENT-B","present-b@example.com",credential);
        using var owner=factory.CreateClient();using var other=factory.CreateClient();
        var a=await Login(anon,"present-a@example.com",credential);
        var b=await Login(anon,"present-b@example.com",credential);
        Authenticate(owner,a);Authenticate(other,b);
        const string root="/api/tenant/catalog";
        object Product(string unit="unit",long version=0)=>new {Name="Agua",UnitCode=unit,BasePrice=1m,TaxPercentage=10m,Version=version};
        using var ap=await owner.PostAsJsonAsync(root+"/products",Product());Assert.Equal(HttpStatusCode.Created,ap.StatusCode);
        using var bp=await other.PostAsJsonAsync(root+"/products",Product());Assert.Equal(HttpStatusCode.Created,bp.StatusCode);
        var id=(await ap.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        var idB=(await bp.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        var path=root+"/products/"+id+"/presentations";var otherPath=root+"/products/"+idB+"/presentations";
        object Presentation(string label="Caja",string? barcode="001234",decimal factor=24,long version=0,bool active=true)=>new {Name=label,UnitCode="box",BaseQuantity=factor,Price=20m,Barcode=barcode,Version=version,IsActive=active};
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(path,Presentation(factor:0))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PostAsJsonAsync(path,Presentation())).StatusCode);
        using var made=await owner.PostAsJsonAsync(path,Presentation());Assert.Equal(HttpStatusCode.Created,made.StatusCode);
        var row=(await made.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(path,Presentation("Otra"," 001234 "))).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await other.PostAsJsonAsync(otherPath,Presentation())).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync(path,Presentation("Pack",null,6))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PutAsJsonAsync(root+"/products/"+id,Product("kg",1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PutAsJsonAsync(path+"/"+row,Presentation(factor:12.5m,version:1))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(path+"/"+row,Presentation(factor:12m,version:1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PutAsJsonAsync(path+"/"+row,Presentation(version:1))).StatusCode);
        // Both selector choices must survive creation, editing and a subsequent reload.
        using var archived=await owner.PostAsJsonAsync(path,Presentation("Formato archivado",null,2,active:false));
        Assert.Equal(HttpStatusCode.Created,archived.StatusCode);
        var archivedId=(await archived.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(path+"/"+row,Presentation(factor:12m,version:2,active:false))).StatusCode);
        var afterArchive=await owner.GetFromJsonAsync<PresentationStatePage>(path);
        Assert.False(Assert.Single(afterArchive!.Presentations,x=>x.Id==archivedId).IsActive);
        Assert.False(Assert.Single(afterArchive.Presentations,x=>x.Id==row).IsActive);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(path+"/"+row,Presentation(factor:12m,version:3,active:true))).StatusCode);
        var afterReactivate=await owner.GetFromJsonAsync<PresentationStatePage>(path);
        Assert.True(Assert.Single(afterReactivate!.Presentations,x=>x.Id==row).IsActive);
        var result=await owner.GetFromJsonAsync<CatalogTestPage>(root+"?search=001234");
        Assert.Equal(id,Assert.Single(result!.Products).Id);
        Assert.Equal(1,result.Used);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"/products/"+id+"/state",new {IsActive=false,Version=1L})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(path,Presentation("Pallet",null))).StatusCode);
        await using var c=new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(12m,await c.ExecuteScalarAsync<decimal>("SELECT base_quantity FROM Management.product_presentations WHERE tenant_id=@tenant AND id=@row",new {tenant=a.Tenant!.Id,row}));
        Assert.Equal(0,await c.ExecuteScalarAsync<int>("SELECT current_stock FROM Management.products WHERE id=@id",new {id}));
    }

    [Fact]
    public async Task CommercialDirectoriesSeparateCompaniesAndSuppliers()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"PARTY-A","party-a@example.com",credential);
        await Register(anon,"PARTY-B","party-b@example.com",credential);
        using var owner=factory.CreateClient();using var other=factory.CreateClient();
        Authenticate(owner,await Login(anon,"party-a@example.com",credential));
        Authenticate(other,await Login(anon,"party-b@example.com",credential));
        const string root="/api/tenant/parties/";
        object Party(string name="Distribuciones",string? tax="XYZ123",long version=0,bool active=true)=>new {Name=name,TaxId=tax,Version=version,IsActive=active};
        using var result=await owner.PostAsJsonAsync(root+"clients",Party());
        Assert.Equal(HttpStatusCode.Created,result.StatusCode);
        var id=(await result.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"clients",Party(tax:" xyz123 "))).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync(root+"suppliers",Party())).StatusCode);
        // Receipt supplier picker reads the same active, tenant-scoped directory with actual paging.
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync(root+"suppliers",Party("Distribuciones Norte","XYZ456"))).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync(root+"suppliers",Party("Distribuciones Archivada","XYZ789",active:false))).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await other.PostAsJsonAsync(root+"suppliers",Party("Distribuciones Ajena","XYZ000"))).StatusCode);
        var supplierPage=await owner.GetFromJsonAsync<App.Shared.Models.Operations.PagedRows<App.Shared.Models.Operations.SupplierLookupOption>>(root+"suppliers?state=active&search=Distribuciones&offset=0&limit=1");
        Assert.Equal(2,supplierPage!.Total);
        Assert.Equal("Distribuciones",Assert.Single(supplierPage.Rows).Name);
        var supplierNext=await owner.GetFromJsonAsync<App.Shared.Models.Operations.PagedRows<App.Shared.Models.Operations.SupplierLookupOption>>(root+"suppliers?state=active&search=Distribuciones&offset=1&limit=1");
        Assert.Equal("Distribuciones Norte",Assert.Single(supplierNext!.Rows).Name);
        var supplierByTax=await owner.GetFromJsonAsync<App.Shared.Models.Operations.PagedRows<App.Shared.Models.Operations.SupplierLookupOption>>(root+"suppliers?state=active&search=xyz456&limit=25");
        Assert.Equal("XYZ456",Assert.Single(supplierByTax!.Rows).TaxId);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PutAsJsonAsync(root+"clients/"+id,Party(version:1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await owner.PutAsJsonAsync(root+"suppliers/"+id,Party(version:1))).StatusCode);
        var empty=await other.GetFromJsonAsync<PartyTestPage>(root+"clients");
        Assert.Empty(empty!.Rows);
        Assert.Equal(HttpStatusCode.Created,(await other.PostAsJsonAsync(root+"clients",Party())).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await owner.PutAsJsonAsync(root+"clients/"+id,Party(version:1,active:false))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PutAsJsonAsync(root+"clients/"+id,Party(version:1))).StatusCode);
        var archived=await owner.GetFromJsonAsync<PartyTestPage>(root+"clients?state=archived&search=xyz");
        Assert.Equal(id,Assert.Single(archived!.Rows).Id);
        Assert.False(Assert.Single(archived.Rows).IsActive);
    }
    private sealed record PartyTestRow(Guid Id,bool IsActive);
    private sealed record PartyTestPage(PartyTestRow[] Rows,int Total);

    [Fact]
    public async Task ProductImportIsAtomicAndIdempotentAndExportIsTenantScoped()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"CSV-A","csv-a@example.com",credential);
        await Register(anon,"CSV-B","csv-b@example.com",credential);
        using var owner=factory.CreateClient();using var other=factory.CreateClient();
        Authenticate(owner,await Login(anon,"csv-a@example.com",credential));
        Authenticate(other,await Login(anon,"csv-b@example.com",credential));
        const string root="/api/tenant/catalog";
        await CheckWorkbook(owner,root,"\"Nombre\";\"SKU\"");
        Assert.Equal(HttpStatusCode.Created,(await owner.PostAsJsonAsync(root+"/categories",new {Name="Bebidas propias"})).StatusCode);
        Assert.Equal(HttpStatusCode.Created,(await other.PostAsJsonAsync(root+"/categories",new {Name="Categoría ajena"})).StatusCode);
        using var archived=await owner.PostAsJsonAsync(root+"/categories",new {Name="Archivada",IsActive=false});
        Assert.Equal(HttpStatusCode.Created,archived.StatusCode);
        var listValues=await TemplateListValues(owner,root);
        Assert.Contains("Bebidas propias",listValues);
        Assert.Contains("Unidad",listValues);
        Assert.DoesNotContain("Categoría ajena",listValues);
        Assert.DoesNotContain("Archivada",listValues);
        var invalidCategory=await (await owner.PostAsJsonAsync(root+"/import/preview",new {Csv="Nombre;SKU;Categoria;Unidad;Precio;Impuesto;Activo\nProducto;;Archivada;Unidad;1;21;No"})).Content.ReadFromJsonAsync<CsvPreview>();
        Assert.False(invalidCategory!.CanConfirm);
        const string header="Nombre;SKU;Categoria;Unidad;Precio;Impuesto;Activo\n";
        string csv=header+"=1+1;CSV-1;Bebidas propias;Unidad;2.50;5.25;true\nTomate;;;Kilogramo;1;4;true";
        using var previewResponse=await owner.PostAsJsonAsync(root+"/import/preview",new {Csv=csv});
        Assert.Equal(HttpStatusCode.OK,previewResponse.StatusCode);
        var preview=await previewResponse.Content.ReadFromJsonAsync<CsvPreview>();
        Assert.True(preview!.CanConfirm);
        Assert.Equal(1,preview.UncategorizedCount);
        var key=Guid.NewGuid();var confirm=new {Csv=csv,ConfirmationId=key,PreviewHash=preview.Hash};
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(root+"/import/confirm",confirm)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(root+"/import/confirm",confirm)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/import/confirm",new {Csv=csv,ConfirmationId=Guid.NewGuid(),PreviewHash=preview.Hash})).StatusCode);
        var list=await owner.GetFromJsonAsync<CatalogTestPage>(root);
        Assert.Equal(2,list!.Total);
        var exported=await owner.GetStringAsync(root+"/export");
        Assert.Contains("'=1+1",exported);
        Assert.DoesNotContain("CSV-1",await other.GetStringAsync(root+"/export"));
        var report=await owner.GetFromJsonAsync<ReportPreview>(root+"/export/preview");
        Assert.Equal(2,report!.Matching);
        Assert.Equal(2,report.Active);
        Assert.Equal(1,report.Uncategorized);
        var withCategory=report.Products.Single(x=>x.Sku=="CSV-1");
        var noCategory=await owner.GetFromJsonAsync<ReportPreview>(root+"/export/preview?category=none");
        Assert.Single(noCategory!.Products);
        Assert.Null(noCategory.Products[0].CategoryId);
        Assert.Single((await owner.GetFromJsonAsync<ReportPreview>(root+"/export/preview?category="+withCategory.CategoryId))!.Products);
        Assert.Empty((await other.GetFromJsonAsync<ReportPreview>(root+"/export/preview"))!.Products);
        var request=new {Search="",State="all",Category="all",Format="xlsx",PreviewHash=report.Hash,Ids=new[]{withCategory.Id}};
        using var excel=await owner.PostAsJsonAsync(root+"/export/download",request);
        Assert.Equal(HttpStatusCode.OK,excel.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",excel.Content.Headers.ContentType?.MediaType);
        using(var reportZip=new ZipArchive(new MemoryStream(await excel.Content.ReadAsByteArrayAsync()),ZipArchiveMode.Read))
        using(var reportSheet=reportZip.GetEntry("xl/worksheets/sheet1.xml")!.Open())
        {
            XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            var doc=XDocument.Load(reportSheet);
            Assert.Equal(2,doc.Descendants(ns+"row").Count());
            Assert.DoesNotContain(doc.Descendants(ns+"t"),x=>x.Value=="Tomate");
        }
        using var csvReport=await owner.PostAsJsonAsync(root+"/export/download",new {request.Search,request.State,request.Category,Format="csv",request.PreviewHash,request.Ids});
        Assert.Equal(HttpStatusCode.OK,csvReport.StatusCode);
        Assert.Contains("CSV-1",await csvReport.Content.ReadAsStringAsync());
        Assert.DoesNotContain("Tomate",await csvReport.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict,(await other.PostAsJsonAsync(root+"/export/download",request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/export/download",new {request.Search,request.State,request.Category,request.Format,request.PreviewHash,Ids=new[]{Guid.NewGuid()}})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/export/download",new {request.Search,request.State,request.Category,request.Format,PreviewHash=new string('0',64),request.Ids})).StatusCode);
        var invalid=header+"Valid;NEW-1;;unit;2;21;true\nBad;NEW-2;;missing;1;100;true";
        var bad=await (await owner.PostAsJsonAsync(root+"/import/preview",new {Csv=invalid})).Content.ReadFromJsonAsync<CsvPreview>();
        Assert.False(bad!.CanConfirm);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/import/confirm",new {Csv=invalid,ConfirmationId=Guid.NewGuid(),PreviewHash=bad.Hash})).StatusCode);
        Assert.Equal(2,(await owner.GetFromJsonAsync<CatalogTestPage>(root))!.Total);
    }
    private sealed record ReportProduct(Guid Id,string? Sku,Guid? CategoryId);
    private sealed record ReportPreview(ReportProduct[] Products,int Matching,int Active,int Uncategorized,string Hash);
    private sealed record WorkbookResult(string Csv);
    private static async Task CheckWorkbook(HttpClient owner,string root,string expected)
    {
        using var template=await owner.GetAsync(root+"/template.xlsx");
        Assert.Equal(HttpStatusCode.OK,template.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",template.Content.Headers.ContentType?.MediaType);
        var bytes=await template.Content.ReadAsByteArrayAsync();
        using var converted=await owner.PostAsJsonAsync(root+"/import/workbook",new {Workbook=bytes});
        Assert.Equal(HttpStatusCode.OK,converted.StatusCode);
        Assert.StartsWith(expected,(await converted.Content.ReadFromJsonAsync<WorkbookResult>())!.Csv);
        using var bad=await owner.PostAsJsonAsync(root+"/import/workbook",new {Workbook=new byte[]{1,2,3}});
        Assert.Equal(HttpStatusCode.BadRequest,bad.StatusCode);
    }
    private static async Task<string[]> TemplateListValues(HttpClient owner,string root)
    {
        using var response=await owner.GetAsync(root+"/template.xlsx");
        response.EnsureSuccessStatusCode();
        using var bytes=new MemoryStream(await response.Content.ReadAsByteArrayAsync());
        using var zip=new ZipArchive(bytes,ZipArchiveMode.Read);
        using var sheet=zip.GetEntry("xl/worksheets/sheet2.xml")!.Open();
        XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        return XDocument.Load(sheet).Descendants(ns+"t").Select(x=>x.Value).ToArray();
    }
    private sealed record CsvPreview(string Hash,bool CanConfirm,int UncategorizedCount=0);

    [Fact]
    public async Task CommercialImportIsAtomicAndIdempotentByDirectory()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"PCSV-A","pcsv-a@example.com",credential);
        using var owner=factory.CreateClient();Authenticate(owner,await Login(anon,"pcsv-a@example.com",credential));
        const string root="/api/tenant/parties/";
        await CheckWorkbook(owner,root+"clients","\"Nombre\";\"TipoDocumento\"");
        await CheckWorkbook(owner,root+"suppliers","\"Nombre\";\"TipoDocumento\"");
        const string header="Nombre;TipoDocumento;Documento;Contacto;Correo;Telefono;Direccion;Activo\n";
        string csv=header+"Empresa;;X123;;;;;true\nSin documento;;;;;;;true";
        var preview=await (await owner.PostAsJsonAsync(root+"clients/import/preview",new {Csv=csv})).Content.ReadFromJsonAsync<CsvPreview>();
        Assert.True(preview!.CanConfirm);
        var confirmation=new {Csv=csv,ConfirmationId=Guid.NewGuid(),PreviewHash=preview.Hash};
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(root+"clients/import/confirm",confirmation)).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(root+"clients/import/confirm",confirmation)).StatusCode);
        Assert.Equal(2,(await owner.GetFromJsonAsync<PartyTestPage>(root+"clients"))!.Total);
        Assert.Equal(HttpStatusCode.OK,(await owner.PostAsJsonAsync(root+"suppliers/import/confirm",confirmation)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"clients/import/confirm",new {Csv=csv,ConfirmationId=Guid.NewGuid(),PreviewHash=preview.Hash})).StatusCode);
        Assert.Equal(2,(await owner.GetFromJsonAsync<PartyTestPage>(root+"clients"))!.Total);
        Assert.Equal(2,(await owner.GetFromJsonAsync<PartyTestPage>(root+"suppliers"))!.Total);
    }

    [Fact]
    public async Task CommercialFlowUsesFefoReservationSnapshotsCollectionsAndTenantIsolation()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"OPS-A","ops-a@example.com",credential);
        await Register(anon,"OPS-B","ops-b@example.com",credential);
        using var owner=factory.CreateClient();using var other=factory.CreateClient();
        var a=await Login(anon,"ops-a@example.com",credential);Authenticate(owner,a);
        Authenticate(other,await Login(anon,"ops-b@example.com",credential));
        var tenant=a.Tenant!.Id;
        await using var dbConnection=new NpgsqlConnection(db.ConnectionString);
        await dbConnection.ExecuteAsync("UPDATE Management.tenants SET address='Calle Ejemplo 1',legal_name='Operaciones A' WHERE id=@tenant",new {tenant});
        const string root="/api/tenant/operations";
        async Task<Guid> Post(HttpClient client,string path,object body,HttpStatusCode expected=HttpStatusCode.OK)
        {
            using var response=await client.PostAsJsonAsync(path,body);
            Assert.True(response.StatusCode==expected,$"{path}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        }
        var product=await Post(owner,"/api/tenant/catalog/products",new {Name="Agua",Sku="OPS-1",UnitCode="unit",BasePrice=2.50m,TaxPercentage=10m},HttpStatusCode.Created);
        var lookup=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OperationOptions>(root+"/order-options?search=ops-1"))!;
        var found=Assert.Single(lookup.Products);Assert.Equal(product,found.Id);Assert.Equal("OPS-1",found.Sku);Assert.Equal("Agua",found.Name);Assert.False(lookup.HasMoreProducts);
        Assert.Equal(product,Assert.Single((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OperationOptions>(root+"/order-options?search=agua"))!.Products).Id);
        Assert.Empty((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OperationOptions>(root+"/order-options?search=ops-1&offset=100"))!.Products);
        Assert.Empty((await other.GetFromJsonAsync<ClickGest.Application.Features.Operations.OperationOptions>(root+"/order-options?search=ops-1"))!.Products);
        var supplier=await Post(owner,"/api/tenant/parties/suppliers",new {Name="Proveedor Ops",TaxId="SUP1"},HttpStatusCode.Created);
        var client=await Post(owner,"/api/tenant/parties/clients",new {Name="Cliente Ops",TaxId="CLI1",Address="Calle Cliente 2"},HttpStatusCode.Created);
        await Post(owner,root+"/inventory/settings",new {OperationId=Guid.NewGuid(),ProductId=product,RequiresLot=true,RequiresExpiry=true});
        var first=new {OperationId=Guid.NewGuid(),ProductId=product,SupplierId=supplier,Quantity=6m,LotCode="FIRST",ExpiresOn=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10))};
        var later=new {OperationId=Guid.NewGuid(),ProductId=product,SupplierId=supplier,Quantity=12m,LotCode="LATER",ExpiresOn=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30))};
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",new {OperationId=Guid.NewGuid(),first.ProductId,first.SupplierId,Quantity=0.9m,first.LotCode,first.ExpiresOn})).StatusCode);
        var firstLot=await Post(owner,root+"/inventory/receipts",first);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/adjustments",new {OperationId=Guid.NewGuid(),LotId=firstLot,Quantity=0.9m,Reason="No admite fracciones"})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/orders",new {OperationId=Guid.NewGuid(),ClientId=client,Lines=new[]{new {ProductId=product,Quantity=0.9m}}})).StatusCode);
        Assert.Equal(firstLot,await Post(owner,root+"/inventory/receipts",first));
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/inventory/receipts",new {first.OperationId,first.ProductId,first.SupplierId,Quantity=7m,first.LotCode,first.ExpiresOn})).StatusCode);
        await Post(owner,root+"/inventory/receipts",later);
        Assert.Equal(HttpStatusCode.BadRequest,(await other.PostAsJsonAsync(root+"/inventory/receipts",first)).StatusCode);
        // Server pagination is independent of the product page, filters apply before counts.
        var stockPage=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.StockPage>(root+"/inventory/products?pageSize=1&search=OPS-1"))!;
        Assert.Equal(1,stockPage.Total);Assert.Equal(product,Assert.Single(stockPage.Rows).Id);
        var lotPage=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots?pageSize=1"))!;
        var nextLotPage=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots?pageSize=1&offset=1"))!;
        Assert.Equal(2,lotPage.Total);Assert.Equal(2,nextLotPage.Total);
        Assert.Equal("FIRST",Assert.Single(lotPage.Rows).LotCode);
        Assert.Equal(6m,Assert.Single(lotPage.Rows).Available);Assert.True(Assert.Single(lotPage.Rows).ControlComplete);Assert.True(Assert.Single(lotPage.Rows).IsExpiring);Assert.False(Assert.Single(lotPage.Rows).IsExpired);Assert.Equal("LATER",Assert.Single(nextLotPage.Rows).LotCode);
        var filteredLotPage=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots?search=LATER"))!;
        Assert.Equal(1,filteredLotPage.Total);Assert.Equal("LATER",Assert.Single(filteredLotPage.Rows).LotCode);
        var moves=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockMovement>>(root+"/inventory/movements?pageSize=1"))!;
        var moreMoves=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockMovement>>(root+"/inventory/movements?pageSize=1&offset=1"))!;
        Assert.Equal(2,moves.Total);Assert.Equal(2,moreMoves.Total);Assert.NotEqual(Assert.Single(moves.Rows).Id,Assert.Single(moreMoves.Rows).Id);
        var isolatedLots=(await other.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots"))!;
        Assert.Empty(isolatedLots.Rows);Assert.Equal(0,isolatedLots.Total);
        var isolatedMoves=(await other.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockMovement>>(root+"/inventory/movements"))!;
        Assert.Empty(isolatedMoves.Rows);Assert.Equal(0,isolatedMoves.Total);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(root+"/inventory/lots?pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(root+"/inventory/movements?offset=-1")).StatusCode);
        var inv=await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.InventoryPage>(root+"/inventory");
        Assert.Equal(18m,Assert.Single(inv!.Products).OnHand);
        await Post(owner,root+"/inventory/lots/state",new {OperationId=Guid.NewGuid(),LotId=firstLot,Blocked=true,Reason="Control de calidad"});
        var blockedLots=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots?search=FIRST"))!;
        Assert.True(Assert.Single(blockedLots.Rows).Blocked);
        Assert.Equal(0m,Assert.Single(blockedLots.Rows).Available);
        await Post(owner,root+"/inventory/lots/state",new {OperationId=Guid.NewGuid(),LotId=firstLot,Blocked=false,Reason="Control superado"});
        // A stock conflict must provide a user-facing reason and roll back every reservation and order line.
        using(var rejected=await owner.PostAsJsonAsync(root+"/orders",new {OperationId=Guid.NewGuid(),ClientId=client,Lines=new[]{new {ProductId=product,Quantity=19m}}}))
        {
            Assert.Equal(HttpStatusCode.Conflict,rejected.StatusCode);
            using var problem=System.Text.Json.JsonDocument.Parse(await rejected.Content.ReadAsStringAsync());
            Assert.Equal("Existencias disponibles insuficientes para Agua.",problem.RootElement.GetProperty("title").GetString());
        }
        Assert.Equal(0,(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderPage>(root+"/orders"))!.Total);
        var unchangedStock=Assert.Single((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.StockPage>(root+"/inventory/products"))!.Rows);
        Assert.Equal(18m,unchangedStock.OnHand);Assert.Equal(0m,unchangedStock.Reserved);
        // Drafts have their own lifecycle; even excessive quantities may be saved without reservations.
        var balance=Assert.Single((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OperationOptions>(root+"/order-options?search=ops-1"))!.Products);
        Assert.Equal(18m,balance.OnHand);Assert.Equal(0m,balance.Reserved);Assert.Equal(18m,balance.Available);
        var draftId=Guid.NewGuid();
        var saveDraft=new {OperationId=Guid.NewGuid(),DraftId=draftId,Version=0,ClientId=client,Lines=new[]{new {ProductId=product,Quantity=19m}}};
        Assert.Equal(draftId,await Post(owner,root+"/order-drafts/save",saveDraft));
        Assert.Equal(draftId,await Post(owner,root+"/order-drafts/save",saveDraft));
        var draft=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDraftDetails>(root+"/order-drafts/"+draftId))!;
        Assert.Equal(1,draft.Draft.Version);Assert.Equal(19m,Assert.Single(draft.Lines).Input.Quantity);
        Assert.Equal(18m,Assert.Single(draft.Stock).Available);
        Assert.Equal(1,(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.OrderDraftRow>>(root+"/order-drafts"))!.Total);
        Assert.Equal(0,(await other.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.OrderDraftRow>>(root+"/order-drafts"))!.Total);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(root+"/order-drafts/"+draftId)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await other.PostAsJsonAsync(root+"/order-drafts/"+draftId+"/delete",new {OperationId=Guid.NewGuid(),Version=1})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/order-drafts/"+draftId+"/confirm",new {OperationId=Guid.NewGuid(),Version=1})).StatusCode);
        Assert.Equal(0,(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderPage>(root+"/orders"))!.Total);
        Assert.Equal(0m,Assert.Single((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.StockPage>(root+"/inventory/products"))!.Rows).Reserved);
        Assert.Equal(19m,Assert.Single((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDraftDetails>(root+"/order-drafts/"+draftId))!.Lines).Input.Quantity);
        var update=new {OperationId=Guid.NewGuid(),DraftId=draftId,Version=1,ClientId=client,Lines=new[]{new {ProductId=product,Quantity=8m,Discount=0m,SurchargeRate=1.4m}}};
        Assert.Equal(draftId,await Post(owner,root+"/order-drafts/save",update));
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/order-drafts/save",new {OperationId=Guid.NewGuid(),DraftId=draftId,Version=1,ClientId=client,Lines=update.Lines})).StatusCode);
        var confirm=new {OperationId=Guid.NewGuid(),Version=2};
        var orderId=await Post(owner,root+"/order-drafts/"+draftId+"/confirm",confirm);
        Assert.Equal(orderId,await Post(owner,root+"/order-drafts/"+draftId+"/confirm",confirm));
        Assert.Equal(HttpStatusCode.NotFound,(await owner.GetAsync(root+"/order-drafts/"+draftId)).StatusCode);
        var reservedBalance=Assert.Single((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OperationOptions>(root+"/order-options?search=ops-1"))!.Products);
        Assert.Equal(8m,reservedBalance.Reserved);Assert.Equal(10m,reservedBalance.Available);
        var discardId=Guid.NewGuid();
        await Post(owner,root+"/order-drafts/save",new {OperationId=Guid.NewGuid(),DraftId=discardId,Version=0,ClientId=client,Lines=Array.Empty<object>()});
        await Post(owner,root+"/order-drafts/"+discardId+"/delete",new {OperationId=Guid.NewGuid(),Version=1});
        Assert.Equal(HttpStatusCode.NotFound,(await owner.GetAsync(root+"/order-drafts/"+discardId)).StatusCode);
        var order=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDetails>(root+"/orders/"+orderId))!;
        var line=Assert.Single(order.Lines);
        Assert.Equal(6m,order.Allocations.Single(x=>x.LotCode=="FIRST").Reserved);
        Assert.Equal(2m,order.Allocations.Single(x=>x.LotCode=="LATER").Reserved);
        var reservedLots=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots"))!;
        Assert.Equal(0m,reservedLots.Rows.Single(x=>x.LotCode=="FIRST").Available);
        Assert.Equal(10m,reservedLots.Rows.Single(x=>x.LotCode=="LATER").Available);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(root+"/orders/"+orderId)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/inventory/adjustments",new {OperationId=Guid.NewGuid(),LotId=firstLot,Quantity=-1m,Reason="No invade reserva"})).StatusCode);
        await Post(owner,root+"/orders/"+orderId+"/prepare",new {OperationId=Guid.NewGuid()});
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/orders/"+orderId+"/deliver",new {OperationId=Guid.NewGuid(),Lines=new[]{new {LineId=line.Id,Quantity=0.9m}}})).StatusCode);
        // Delivery requirements must be discoverable without attempting any stock mutation.
        Assert.True((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDetails>(root+"/orders/"+orderId))!.DeliveryReadiness!.Ready);
        await dbConnection.ExecuteAsync("UPDATE Management.tenants SET address=NULL WHERE id=@tenant; UPDATE Management.business_clients SET address=NULL WHERE tenant_id=@tenant AND id=@client",new {tenant,client});
        var incomplete=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDetails>(root+"/orders/"+orderId))!.DeliveryReadiness!;
        Assert.False(incomplete.Ready);Assert.Contains("Dirección",incomplete.CompanyMissing);Assert.Contains("Dirección",incomplete.ClientMissing);
        using(var rejected=await owner.PostAsJsonAsync(root+"/orders/"+orderId+"/deliver",new {OperationId=Guid.NewGuid(),Lines=new[]{new {LineId=line.Id,Quantity=4m}}}))
        {
            Assert.Equal(HttpStatusCode.Conflict,rejected.StatusCode);
            var problem=await rejected.Content.ReadAsStringAsync();Assert.Contains("Empresa:",problem);Assert.Contains("Cliente:",problem);
        }
        var unchanged=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDetails>(root+"/orders/"+orderId))!;
        Assert.Equal(0m,Assert.Single(unchanged.Lines).Delivered);Assert.Equal(8m,unchanged.Allocations.Sum(x=>x.Reserved));Assert.Equal("PREPARED",unchanged.Order.Status);
        await dbConnection.ExecuteAsync("UPDATE Management.tenants SET address='Calle Ejemplo 1' WHERE id=@tenant; UPDATE Management.business_clients SET address='Calle Cliente 2' WHERE tenant_id=@tenant AND id=@client",new {tenant,client});
        Assert.True((await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDetails>(root+"/orders/"+orderId))!.DeliveryReadiness!.Ready);
        var part=new {OperationId=Guid.NewGuid(),Lines=new[]{new {LineId=line.Id,Quantity=4m}}};
        var doc=await Post(owner,root+"/orders/"+orderId+"/deliver",part);
        Assert.Equal(doc,await Post(owner,root+"/orders/"+orderId+"/deliver",part));
        var document=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.DocumentDetails>(root+"/documents/"+doc))!;
        Assert.Equal(10m,document.Document.Net);
        Assert.Equal(1m,document.Document.Tax);
        Assert.Equal(0.14m,document.Document.Surcharge);
        Assert.Equal(11.14m,document.Document.Total);
        Assert.Equal("FIRST",Assert.Single(document.Lots).LotCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(root+"/documents/"+doc)).StatusCode);
        using var pdf=await owner.GetAsync(root+"/documents/"+doc+"/pdf");
        Assert.Equal(HttpStatusCode.OK,pdf.StatusCode);
        Assert.StartsWith("%PDF-1.4",System.Text.Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync()));
        var firstCollection=new {OperationId=Guid.NewGuid(),Amount=2m,Method="CASH"};
        Assert.Equal(await Post(owner,root+"/documents/"+doc+"/collections",firstCollection),await Post(owner,root+"/documents/"+doc+"/collections",firstCollection));
        await Post(owner,root+"/documents/"+doc+"/collections",new {OperationId=Guid.NewGuid(),Amount=3m,Method="CARD"});
        var payment=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.CollectionStatus>(root+"/documents/"+doc+"/collections"))!;
        Assert.Equal(6.14m,payment.Pending);
        var withCollections=(await owner.GetFromJsonAsync<Ops.DocumentPage>(root+"/documents/with-collections?pageSize=1"))!;
        Assert.Equal(doc,Assert.Single(withCollections.Rows).Id);
        var collectionSummary=Assert.Single(withCollections.Collections!);
        Assert.Equal(doc,collectionSummary.DocumentId);Assert.Equal(5m,collectionSummary.Collected);Assert.Equal(6.14m,collectionSummary.Pending);Assert.False(collectionSummary.Returned);
        var plainDocuments=(await owner.GetFromJsonAsync<Ops.DocumentPage>(root+"/documents?pageSize=1"))!;
        Assert.Null(plainDocuments.Collections);
        var otherDocuments=(await other.GetFromJsonAsync<Ops.DocumentPage>(root+"/documents/with-collections"))!;
        Assert.DoesNotContain(otherDocuments.Collections!,x=>x.DocumentId==doc);

        var pagedPayment=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.CollectionStatus>(root+"/documents/"+doc+"/collections?pageSize=1"))!;
        var nextPayment=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.CollectionStatus>(root+"/documents/"+doc+"/collections?pageSize=1&offset=1"))!;
        Assert.Equal(2,pagedPayment.TotalPayments);Assert.Equal(2,nextPayment.TotalPayments);
        Assert.Equal(5m,pagedPayment.Collected);Assert.Equal(6.14m,nextPayment.Pending);
        Assert.NotEqual(Assert.Single(pagedPayment.Payments).Id,Assert.Single(nextPayment.Payments).Id);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/documents/"+doc+"/collections",new {OperationId=Guid.NewGuid(),Amount=20m,Method="CASH"})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/documents/"+doc+"/return",new {OperationId=Guid.NewGuid()})).StatusCode);
        var doc2=await Post(owner,root+"/orders/"+orderId+"/deliver",new {OperationId=Guid.NewGuid(),part.Lines});
        var reversal=await Post(owner,root+"/documents/"+doc2+"/return",new {OperationId=Guid.NewGuid()});
        Assert.Equal(-11.14m,(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.DocumentDetails>(root+"/documents/"+reversal))!.Document.Total);
        var returnedDocuments=(await owner.GetFromJsonAsync<Ops.DocumentPage>(root+"/documents/with-collections"))!;
        Assert.True(returnedDocuments.Collections!.Single(x=>x.DocumentId==doc2).Returned);
        Assert.True(returnedDocuments.Collections!.Single(x=>x.DocumentId==reversal).Returned);
        Assert.Equal(0m,returnedDocuments.Collections!.Single(x=>x.DocumentId==reversal).Pending);

        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(root+"/documents/"+doc2+"/return",new {OperationId=Guid.NewGuid()})).StatusCode);
        inv=await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.InventoryPage>(root+"/inventory");
        Assert.Equal(14m,Assert.Single(inv!.Products).OnHand);Assert.Equal(0m,Assert.Single(inv.Products).Reserved);
        var compete=await Task.WhenAll(Enumerable.Range(0,2).Select(_=>owner.PostAsJsonAsync(root+"/orders",new {OperationId=Guid.NewGuid(),ClientId=client,Lines=new[]{new {ProductId=product,Quantity=12m}}})));
        var success=Assert.Single(compete,x=>x.StatusCode==HttpStatusCode.OK);
        Assert.Single(compete,x=>x.StatusCode==HttpStatusCode.Conflict);
        var reserved=(await success.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        foreach(var response in compete)response.Dispose();
        await Post(owner,root+"/orders/"+reserved+"/cancel",new {OperationId=Guid.NewGuid()});
        Assert.Equal(0m,await dbConnection.ExecuteScalarAsync<decimal>("SELECT sum(reserved) FROM Management.stock_lots WHERE tenant_id=@tenant",new {tenant}));
        Assert.Equal(14m,await dbConnection.ExecuteScalarAsync<decimal>("SELECT sum(quantity) FROM Management.stock_movements WHERE tenant_id=@tenant",new {tenant}));
        var from=DateTime.UtcNow.AddDays(-1).ToString("yyyy-MM-dd");var to=DateTime.UtcNow.AddDays(1).ToString("yyyy-MM-dd");
        using var xlsx=await owner.GetAsync(root+$"/export?from={from}&to={to}&format=xlsx");
        Assert.Equal(HttpStatusCode.OK,xlsx.StatusCode);
        using var zipped=new ZipArchive(new MemoryStream(await xlsx.Content.ReadAsByteArrayAsync()),ZipArchiveMode.Read);
        Assert.NotNull(zipped.GetEntry("xl/worksheets/sheet1.xml"));Assert.NotNull(zipped.GetEntry("xl/worksheets/sheet2.xml"));
        using(var reader=new StreamReader(zipped.GetEntry("xl/worksheets/sheet1.xml")!.Open())){var xml=await reader.ReadToEndAsync();Assert.Contains("Fecha UTC",xml);Assert.Contains("Fecha España (Europe/Madrid)",xml);}
        var summary=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.ReportSummary>(root+"/summary"))!;
        Assert.Equal(11.14m,summary.DeliveredTotal);Assert.Equal(5m,summary.Collected);Assert.Equal(6.14m,summary.Pending);
        var dashboard=(await owner.GetFromJsonAsync<Ops.SalesDashboard>(root+$"/dashboard?from={from}&to={to}"))!;
        Assert.Equal(11.14m,dashboard.Points.Sum(x=>x.Total));
        Assert.Equal(5m,dashboard.Points.Sum(x=>x.Collected));
        Assert.Empty((await other.GetFromJsonAsync<Ops.SalesDashboard>(root+$"/dashboard?from={from}&to={to}"))!.Points);
        var monthly=(await owner.GetFromJsonAsync<Ops.SalesDashboard>(root+$"/dashboard?from={from}&to={to}&group=month"))!;
        Assert.Equal(11.14m,monthly.Points.Sum(x=>x.Total));
        Assert.All(monthly.Points,x=>Assert.Equal(1,x.Period.Day));
        var today=ClickGest.Shared.Time.BusinessTime.Today.ToString("yyyy-MM-dd");
        var hourly=(await owner.GetFromJsonAsync<Ops.SalesDashboard>(root+$"/dashboard?from={today}&to={today}&group=hour"))!;
        Assert.Equal(11.14m,hourly.Points.Sum(x=>x.Total));
        Assert.All(hourly.Points,x=>Assert.Equal(0,x.Period.Minute));
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(root+$"/dashboard?from={from}&to={to}&group=hour")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(root+$"/dashboard?from={from}&to={to}&group=invalid")).StatusCode);
        var counters=(await owner.GetFromJsonAsync<Ops.DashboardOrderCounts>(root+$"/dashboard/orders?from={from}&to={to}"))!;
        Assert.True(counters.PeriodOrders>0);
        Assert.Equal(summary.PendingOrders,counters.PendingOrders);
        Assert.Equal(new Ops.DashboardOrderCounts(0,0),await other.GetFromJsonAsync<Ops.DashboardOrderCounts>(root+$"/dashboard/orders?from={from}&to={to}"));
        var rankingPath=root+$"/reports/products?from={from}&to={to}";
        var ranking=(await owner.GetFromJsonAsync<Ops.PagedRows<Ops.ProductSalesRank>>(rankingPath+"&pageSize=5"))!;
        Assert.Equal(1,ranking.Total);
        var ranked=Assert.Single(ranking.Rows);
        Assert.Equal(product,ranked.ProductId);Assert.Equal(10m,ranked.Net);Assert.Equal(4m,ranked.Quantity);Assert.Equal("unit",ranked.Unit);
        var quantityRanking=(await owner.GetFromJsonAsync<Ops.PagedRows<Ops.ProductSalesRank>>(rankingPath+"&sort=quantity&unit=unit&search=OPS-1"))!;
        Assert.Equal(ranked,Assert.Single(quantityRanking.Rows));
        Assert.Empty((await owner.GetFromJsonAsync<Ops.PagedRows<Ops.ProductSalesRank>>(rankingPath+"&sort=quantity&unit=kg"))!.Rows);
        Assert.Empty((await owner.GetFromJsonAsync<Ops.PagedRows<Ops.ProductSalesRank>>(rankingPath+"&category=missing"))!.Rows);
        var beyond=(await owner.GetFromJsonAsync<Ops.PagedRows<Ops.ProductSalesRank>>(rankingPath+"&pageSize=10&offset=1"))!;
        Assert.Equal(1,beyond.Total);Assert.Empty(beyond.Rows);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(rankingPath+"&sort=quantity")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(rankingPath+"&sort=invalid")).StatusCode);
        var foreignRanking=(await other.GetFromJsonAsync<Ops.PagedRows<Ops.ProductSalesRank>>(rankingPath))!;
        Assert.Equal(0,foreignRanking.Total);Assert.Empty(foreignRanking.Rows);
        var paymentPath=root+$"/reports/payments?from={from}&to={to}";
        var reportPayments=(await owner.GetFromJsonAsync<Ops.CommercialPaymentReport>(paymentPath))!;
        Assert.Equal(5m,reportPayments.Methods.Sum(x=>x.Amount));Assert.Equal(2,reportPayments.Methods.Sum(x=>x.Count));
        Assert.Equal(6.14m,reportPayments.Outstanding);Assert.Equal(3m,reportPayments.Methods.Single(x=>x.Method=="CARD").Amount);
        var foreignPayments=(await other.GetFromJsonAsync<Ops.CommercialPaymentReport>(paymentPath))!;
        Assert.Empty(foreignPayments.Methods);Assert.Equal(0m,foreignPayments.Outstanding);
        var managementPath=root+$"/reports/export?from={from}&to={today}";
        const string sections="dashboard,sales,products,clients,payments,documents,lines,taxes,inventory,suppliers";
        using(var managed=await owner.GetAsync(managementPath+"&format=xlsx&sections="+sections))
        {
            Assert.Equal(HttpStatusCode.OK,managed.StatusCode);
            using var zip=new ZipArchive(new MemoryStream(await managed.Content.ReadAsByteArrayAsync()),ZipArchiveMode.Read);
            Assert.NotNull(zip.GetEntry("xl/charts/chart1.xml"));
            using var workbook=zip.GetEntry("xl/workbook.xml")!.Open();
            var workbookXml=XDocument.Load(workbook);
            XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            Assert.Contains(workbookXml.Descendants(ns+"sheet"),x=>(string?)x.Attribute("name")=="Lotes actuales");
            Assert.Contains(workbookXml.Descendants(ns+"sheet"),x=>(string?)x.Attribute("name")=="Recepciones");
            using var products=zip.GetEntry("xl/worksheets/sheet3.xml")!.Open();
            Assert.Contains("OPS-1",XDocument.Load(products).ToString());
        }
        using(var foreign=await other.GetAsync(managementPath+"&format=data&sections=products"))
        {
            Assert.Equal(HttpStatusCode.OK,foreign.StatusCode);
            using var zip=new ZipArchive(new MemoryStream(await foreign.Content.ReadAsByteArrayAsync()),ZipArchiveMode.Read);
            using var products=zip.GetEntry("xl/worksheets/sheet2.xml")!.Open();
            Assert.DoesNotContain("OPS-1",XDocument.Load(products).ToString());
        }
        using(var managementPdf=await owner.GetAsync(managementPath+"&format=pdf&sections=dashboard,inventory,suppliers"))
        {
            Assert.Equal(HttpStatusCode.OK,managementPdf.StatusCode);
            Assert.Contains("DOCUMENTO COMERCIAL NO FISCAL",System.Text.Encoding.Latin1.GetString(await managementPdf.Content.ReadAsByteArrayAsync()));
        }
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.GetAsync(managementPath+"&format=xlsx&sections=invalid")).StatusCode);

        var image=Convert.FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/2wBDAQkJCQwLDBgNDRgyIRwhMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjIyMjL/wAARCAAIABADASIAAhEBAxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgECBAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpjZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6/9oADAMBAAIRAxEAPwDkaKKK+8Ef/9k=");
        Assert.NotNull(Ops.DocumentLogo.Parse(image));
        await Post(owner,root+"/branding",new Ops.LogoInput(Guid.NewGuid(),image));
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/branding",new Ops.LogoInput(Guid.NewGuid(),new byte[]{1,2,3}))).StatusCode);
        var directDraft=Guid.NewGuid();
        await Post(owner,root+"/order-drafts/save",new Ops.SaveOrderDraftInput(Guid.NewGuid(),directDraft,0,client,[new Ops.OrderLineInput(product,null,99m)]));
        var directPath=root+"/order-drafts/"+directDraft+"/direct-sale";
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(directPath,new Ops.DirectSaleInput(Guid.NewGuid(),1,"CASH",null))).StatusCode);
        Assert.Equal(14m,await dbConnection.ExecuteScalarAsync<decimal>("SELECT sum(on_hand) FROM Management.stock_lots WHERE tenant_id=@tenant",new {tenant}));
        await Post(owner,root+"/order-drafts/save",new Ops.SaveOrderDraftInput(Guid.NewGuid(),directDraft,1,client,[new Ops.OrderLineInput(product,null,1m)]));
        var sale=new Ops.DirectSaleInput(Guid.NewGuid(),2,"CASH","EXT-1");
        var saleId=await Post(owner,directPath,sale);
        Assert.Equal(saleId,await Post(owner,directPath,sale));
        Assert.Equal(13m,await dbConnection.ExecuteScalarAsync<decimal>("SELECT sum(on_hand) FROM Management.stock_lots WHERE tenant_id=@tenant",new {tenant}));
        var salePayment=(await owner.GetFromJsonAsync<Ops.CollectionStatus>(root+"/documents/"+saleId+"/collections"))!;
        Assert.Equal(salePayment.Total,salePayment.Collected);Assert.Equal(0m,salePayment.Pending);
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(root+"/documents/"+saleId+"/pdf")).StatusCode);
        await Post(owner,root+"/branding",new Ops.LogoInput(Guid.NewGuid(),null));
        var newPdf=System.Text.Encoding.Latin1.GetString(await owner.GetByteArrayAsync(root+"/documents/"+saleId+"/pdf"));
        Assert.Contains("/Subtype /Image",newPdf);Assert.Contains("DOCUMENTO COMERCIAL NO FISCAL",newPdf);
        var oldPdf=System.Text.Encoding.Latin1.GetString(await owner.GetByteArrayAsync(root+"/documents/"+doc+"/pdf"));
        Assert.DoesNotContain("/Subtype /Image",oldPdf);
        var anonymousDraft=Guid.NewGuid();
        await Post(owner,root+"/order-drafts/save",new Ops.SaveOrderDraftInput(Guid.NewGuid(),anonymousDraft,0,null,[new Ops.OrderLineInput(product,null,1m)]));
        var anonymousPath=root+"/order-drafts/"+anonymousDraft+"/direct-sale";
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(anonymousPath,new Ops.DirectSaleInput(Guid.NewGuid(),1,"CARD",null,true))).StatusCode);
        var anonymousSale=new Ops.DirectSaleInput(Guid.NewGuid(),1,"CARD","T-001",true);
        var anonymousId=await Post(owner,anonymousPath,anonymousSale);
        Assert.Equal(anonymousId,await Post(owner,anonymousPath,anonymousSale));
        Assert.Equal(12m,await dbConnection.ExecuteScalarAsync<decimal>("SELECT sum(on_hand) FROM Management.stock_lots WHERE tenant_id=@tenant",new {tenant}));
        Assert.True(await dbConnection.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.commercial_orders WHERE tenant_id=@tenant AND client_id IS NULL AND external_document_reference='T-001')",new {tenant}));
        Assert.Equal("VTA",await dbConnection.ExecuteScalarAsync<string>("SELECT series FROM Management.commercial_documents WHERE id=@anonymousId",new {anonymousId}));
        Assert.Equal("T-001",await dbConnection.ExecuteScalarAsync<string>("SELECT external_document_reference FROM Management.commercial_documents WHERE id=@anonymousId",new {anonymousId}));
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(root+"/documents/"+anonymousId+"/pdf")).StatusCode);
        await Post(owner,root+"/inventory/settings",new Ops.StockSettingsInput(Guid.NewGuid(),product,true,true,20m));
        await Post(owner,root+"/inventory/alert-preferences",new Ops.SaveAlertPreferences(Guid.NewGuid(),5,true));
        using var alertScope=factory.Services.CreateScope();
        var alertStore=alertScope.ServiceProvider.GetRequiredService<Ops.IOperationsStore>();
        await alertStore.RefreshInventoryAlerts(CancellationToken.None);
        await alertStore.RefreshInventoryAlerts(CancellationToken.None);
        Assert.True(await dbConnection.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.inventory_alerts WHERE tenant_id=@tenant AND kind='LOW_STOCK')",new {tenant}));
        Assert.Equal(1,await dbConnection.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.inventory_alert_mail WHERE tenant_id=@tenant",new {tenant}));
        var invCounts=(await owner.GetFromJsonAsync<Ops.DashboardInventoryCounts>(root+"/dashboard/inventory"))!;
        Assert.Equal(1,invCounts.LowStock);
        Assert.Equal(new Ops.DashboardInventoryCounts(0,0,0),await other.GetFromJsonAsync<Ops.DashboardInventoryCounts>(root+"/dashboard/inventory"));

        // Two independent returns of the same original; preserve amounts down to the last cent.
        var sourceLot=Assert.Single(document.Lots);
        var partial=new Ops.PartialReturnInput(Guid.NewGuid(),[new(sourceLot.DocumentLineId,sourceLot.LotId,1m)],0,null,null);
        var returnPath=root+"/documents/"+doc+"/partial-return";
        Assert.Equal(HttpStatusCode.Conflict,(await other.PostAsJsonAsync(returnPath,partial)).StatusCode);
        var partialId=await Post(owner,returnPath,partial);
        Assert.Equal(partialId,await Post(owner,returnPath,partial));
        Assert.Equal(-2.79m,(await owner.GetFromJsonAsync<Ops.DocumentDetails>(root+"/documents/"+partialId))!.Document.Total);
        var remaining=(await owner.GetFromJsonAsync<Ops.CollectionStatus>(root+"/documents/"+doc+"/collections"))!;
        Assert.Equal(8.35m,remaining.Total);Assert.Equal(3.35m,remaining.Pending);Assert.False(remaining.Returned);
        var excess=partial with {OperationId=Guid.NewGuid(),Lots=[new(sourceLot.DocumentLineId,sourceLot.LotId,4m)]};
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(returnPath,excess)).StatusCode);
        var rest=partial with {OperationId=Guid.NewGuid(),Lots=[new(sourceLot.DocumentLineId,sourceLot.LotId,3m)]};
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(returnPath,rest)).StatusCode);
        var refund=rest with {RefundAmount=5m,RefundMethod="CASH",RefundReference="REF-TEST"};
        var refundId=await Post(owner,returnPath,refund);
        Assert.Equal(refundId,await Post(owner,returnPath,refund));
        var zero=(await owner.GetFromJsonAsync<Ops.CollectionStatus>(root+"/documents/"+doc+"/collections"))!;
        Assert.True(zero.Returned);Assert.Equal(0m,zero.Total);Assert.Equal(0m,zero.Collected);Assert.Equal(0m,zero.Pending);
        Assert.Contains(zero.Payments,x=>x.Amount==-5m);
        Assert.Equal(16m,await dbConnection.ExecuteScalarAsync<decimal>("SELECT sum(on_hand) FROM Management.stock_lots WHERE tenant_id=@tenant",new {tenant}));
        Assert.Equal(11.14m,(await owner.GetFromJsonAsync<Ops.DocumentDetails>(root+"/documents/"+doc))!.Document.Total);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(returnPath,partial with {OperationId=Guid.NewGuid()})).StatusCode);
    }

    [Fact]
    public async Task MultiLineReceiptsArePrivateDraftsAtomicIdempotentAndTraceable()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"RECEIPTS-A","receipts-a@example.com",credential);
        await Register(anon,"RECEIPTS-B","receipts-b@example.com",credential);
        using var owner=factory.CreateClient();using var other=factory.CreateClient();
        var login=await Login(anon,"receipts-a@example.com",credential);Authenticate(owner,login);
        Authenticate(other,await Login(anon,"receipts-b@example.com",credential));
        var tenant=login.Tenant!.Id;
        const string root="/api/tenant/operations";
        const string receipt=root+"/inventory/receipt-documents";
        async Task<Guid> Post(string url,object body,HttpStatusCode expected=HttpStatusCode.OK)
        {
            using var response=await owner.PostAsJsonAsync(url,body);
            Assert.True(response.StatusCode==expected,$"{url}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        }
        var product=await Post("/api/tenant/catalog/products",new {Name="Recepción unidades",UnitCode="unit",BasePrice=2m,TaxPercentage=10m},HttpStatusCode.Created);
        var liquid=await Post("/api/tenant/catalog/products",new {Name="Recepción litros",UnitCode="l",BasePrice=3m,TaxPercentage=21m},HttpStatusCode.Created);
        var supplier=await Post("/api/tenant/parties/suppliers",new {Name="Proveedor recepción",TaxId="SUP-R"},HttpStatusCode.Created);
        await Post(root+"/inventory/settings",new {OperationId=Guid.NewGuid(),ProductId=product,RequiresLot=true,RequiresExpiry=true});
        var expiry=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(40));
        var lines=Enumerable.Range(1,20).Select(i=>new Ops.ReceiptLineInput(product,null,1m,"LOT-"+i,expiry)).Append(new Ops.ReceiptLineInput(liquid,null,0.8m,null,null)).ToArray();
        var id=Guid.NewGuid();
        var save=new Ops.ReceiptInput(Guid.NewGuid(),id,0,supplier,"ALB-001",lines);
        Assert.Equal(id,await Post(receipt+"/save",save));Assert.Equal(id,await Post(receipt+"/save",save));
        var draft=(await owner.GetFromJsonAsync<Ops.InventoryReceiptDetails>(receipt+"/"+id))!;
        Assert.Equal("DRAFT",draft.Receipt.Status);Assert.Equal(21,draft.Receipt.LineCount);Assert.Equal(1,draft.Receipt.Version);
        Assert.All(draft.Lines,l=>Assert.Null(l.LotId));
        Assert.Equal(HttpStatusCode.NotFound,(await other.GetAsync(receipt+"/"+id)).StatusCode);
        Assert.Equal(0,(await other.GetFromJsonAsync<Ops.PagedRows<Ops.InventoryReceiptRow>>(receipt))!.Total);
        async Task<Ops.StockPage> Stock()=> (await owner.GetFromJsonAsync<Ops.StockPage>(root+"/inventory/products"))!;
        Assert.All((await Stock()).Rows,p=>Assert.Equal(0m,p.OnHand));
        var invalid=lines.ToArray();invalid[^1]=invalid[^1] with {Quantity=0.8501m};
        var confirm=save with {OperationId=Guid.NewGuid(),Version=1};
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(receipt+"/confirm",confirm with {Lines=invalid})).StatusCode);
        Assert.All((await Stock()).Rows,p=>Assert.Equal(0m,p.OnHand));
        Assert.Equal(0,(await owner.GetFromJsonAsync<Ops.PagedRows<Ops.StockMovement>>(root+"/inventory/movements"))!.Total);
        Assert.Equal(1,(await owner.GetFromJsonAsync<Ops.InventoryReceiptDetails>(receipt+"/"+id))!.Receipt.Version);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(receipt+"/confirm",confirm with {OperationId=Guid.NewGuid(),Version=0})).StatusCode);
        Assert.Equal(id,await Post(receipt+"/confirm",confirm));
        Assert.Equal(id,await Post(receipt+"/confirm",confirm));
        var confirmed=(await owner.GetFromJsonAsync<Ops.InventoryReceiptDetails>(receipt+"/"+id))!;
        Assert.Equal("CONFIRMED",confirmed.Receipt.Status);Assert.NotNull(confirmed.Receipt.ConfirmedAt);Assert.All(confirmed.Lines,l=>Assert.NotNull(l.LotId));
        Assert.Equal(20m,(await Stock()).Rows.Single(p=>p.Id==product).OnHand);
        Assert.Equal(0.8m,(await Stock()).Rows.Single(p=>p.Id==liquid).OnHand);
        Assert.Equal(21,(await owner.GetFromJsonAsync<Ops.PagedRows<Ops.StockMovement>>(root+"/inventory/movements"))!.Total);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(receipt+"/"+id+"/delete",new Ops.OrderDraftActionInput(Guid.NewGuid(),2))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(receipt+"/save",confirm with {OperationId=Guid.NewGuid(),Version=2})).StatusCode);
        var partial=new Ops.ReceiptInput(Guid.NewGuid(),Guid.NewGuid(),0,supplier," alb-001 ",[lines[0]]);
        Assert.Equal(HttpStatusCode.Conflict,(await owner.PostAsJsonAsync(receipt+"/confirm",partial)).StatusCode);
        Assert.Equal(partial.ReceiptId,await Post(receipt+"/confirm",partial with {OperationId=Guid.NewGuid(),AllowRepeatedReference=true}));
        Assert.Equal(21m,(await Stock()).Rows.Single(p=>p.Id==product).OnHand);
        var list=(await owner.GetFromJsonAsync<Ops.PagedRows<Ops.InventoryReceiptRow>>(receipt+"?search=ALB-001&pageSize=1"))!;
        Assert.Equal(2,list.Total);Assert.Single(list.Rows);
        var discard=new Ops.ReceiptInput(Guid.NewGuid(),Guid.NewGuid(),0,supplier,null,[]);
        await Post(receipt+"/save",discard);
        await Post(receipt+"/"+discard.ReceiptId+"/delete",new Ops.OrderDraftActionInput(Guid.NewGuid(),1));
        Assert.Equal(HttpStatusCode.NotFound,(await owner.GetAsync(receipt+"/"+discard.ReceiptId)).StatusCode);
        await using var connection=new NpgsqlConnection(db.ConnectionString);
        Assert.Equal(21,await connection.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.stock_movements WHERE tenant_id=@tenant AND reference_id=@id",new {tenant,id}));
    }

    [Fact]
    public async Task InventoryLotCodeAndExpiryRequirementsAreIndependent()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"OPS-CONTROL","ops-control@example.com",credential);
        using var owner=factory.CreateClient();
        var login=await Login(anon,"ops-control@example.com",credential);Authenticate(owner,login);
        const string root="/api/tenant/operations";
        async Task<Guid> Post(string path,object body,HttpStatusCode expected=HttpStatusCode.OK)
        {
            using var response=await owner.PostAsJsonAsync(path,body);
            Assert.True(response.StatusCode==expected,$"{path}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        }
        var product=await Post("/api/tenant/catalog/products",new {Name="Control independiente",UnitCode="unit",BasePrice=2m,TaxPercentage=10m},HttpStatusCode.Created);
        var supplier=await Post("/api/tenant/parties/suppliers",new {Name="Proveedor control",TaxId="SUP-C"},HttpStatusCode.Created);
        var client=await Post("/api/tenant/parties/clients",new {Name="Cliente control",TaxId="CLI-C",Address="Calle Cliente 1"},HttpStatusCode.Created);
        async Task Configure(bool lot,bool expiry,HttpStatusCode expected=HttpStatusCode.OK)
        {
            using var response=await owner.PostAsJsonAsync(root+"/inventory/settings",new {OperationId=Guid.NewGuid(),ProductId=product,RequiresLot=lot,RequiresExpiry=expiry});
            Assert.True(response.StatusCode==expected,$"Settings {lot}/{expiry}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            if(expected==HttpStatusCode.OK)
            {
                var stock=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.StockPage>(root+"/inventory/products"))!;
                var row=Assert.Single(stock.Rows);Assert.Equal(lot,row.RequiresLot);Assert.Equal(expiry,row.RequiresExpiry);
                var options=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OperationOptions>(root+"/receipt-options"))!;
                var option=Assert.Single(options.Products);Assert.Equal(lot,option.RequiresLot);Assert.Equal(expiry,option.RequiresExpiry);
            }
        }
        object Receipt(string? code,DateOnly? expires,decimal quantity=1m)=>new {OperationId=Guid.NewGuid(),ProductId=product,SupplierId=supplier,Quantity=quantity,LotCode=code,ExpiresOn=expires};
        var early=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10));
        var later=DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30));
        await Configure(false,false);
        await Configure(true,false);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",Receipt(null,null))).StatusCode);
        await Configure(true,true);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",Receipt("BATCH",null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",Receipt(null,early))).StatusCode);
        await Configure(false,true);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",Receipt(null,null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",Receipt(null,DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1))))).StatusCode);
        var lateId=await Post(root+"/inventory/receipts",Receipt(null,later,3m));
        var earlyId=await Post(root+"/inventory/receipts",Receipt(null,early,2m));
        Assert.NotEqual(lateId,earlyId);
        Assert.Equal(earlyId,await Post(root+"/inventory/receipts",Receipt(null,early,1m)));
        await Configure(true,true,HttpStatusCode.Conflict);
        var lots=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots"))!;
        Assert.Equal(2,lots.Total);Assert.All(lots.Rows,l=>Assert.Empty(l.LotCode));
        Assert.Equal(earlyId,lots.Rows[0].Id);Assert.Equal(3m,lots.Rows[0].OnHand);
        var movements=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockMovement>>(root+"/inventory/movements"))!;
        Assert.Equal(3,movements.Total);Assert.All(movements.Rows,m=>Assert.NotNull(m.ExpiresOn));
        var orderId=await Post(root+"/orders",new {OperationId=Guid.NewGuid(),ClientId=client,Lines=new[]{new {ProductId=product,Quantity=4m}}});
        var order=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.OrderDetails>(root+"/orders/"+orderId))!;
        Assert.Equal(3m,order.Allocations.Single(x=>x.ExpiresOn?.Date==early.ToDateTime(TimeOnly.MinValue)).Reserved);
        Assert.Equal(1m,order.Allocations.Single(x=>x.ExpiresOn?.Date==later.ToDateTime(TimeOnly.MinValue)).Reserved);
        await Post(root+"/orders/"+orderId+"/cancel",new {OperationId=Guid.NewGuid()});
        await Configure(false,false);
        // Existing dated balances retain their identity when requirements are disabled.
        var optionalLot=await Post(root+"/inventory/receipts",Receipt(null,null));
        Assert.NotEqual(earlyId,optionalLot);
        await Configure(false,true,HttpStatusCode.Conflict);
        // Lot-only also accepts an undated receipt when the product has no incompatible stock.
        var lotOnly=await Post("/api/tenant/catalog/products",new {Name="Solo lote",UnitCode="unit",BasePrice=1m,TaxPercentage=10m},HttpStatusCode.Created);
        await Post(root+"/inventory/settings",new {OperationId=Guid.NewGuid(),ProductId=lotOnly,RequiresLot=true,RequiresExpiry=false});
        await Post(root+"/inventory/receipts",new {OperationId=Guid.NewGuid(),ProductId=lotOnly,SupplierId=supplier,Quantity=1m,LotCode="BATCH-1"});
        var lotOnlyPage=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots?search=BATCH-1"))!;
        Assert.Null(Assert.Single(lotOnlyPage.Rows).ExpiresOn);
    }

    [Fact]
    public async Task MeasuredStockAdmitsThreeDecimalsAndRejectsImpreciseWrites()
    {
        await using var factory=Factory();using var anon=factory.CreateClient();
        var credential=TestCredential();
        await Register(anon,"MEASURE-A","measure-a@example.com",credential);
        using var owner=factory.CreateClient();var login=await Login(anon,"measure-a@example.com",credential);Authenticate(owner,login);
        const string root="/api/tenant/operations";
        async Task<Guid> Post(string path,object body,HttpStatusCode status=HttpStatusCode.OK)
        {
            using var response=await owner.PostAsJsonAsync(path,body);
            Assert.True(response.StatusCode==status,$"{path}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<CatalogCreated>())!.Id;
        }
        var product=await Post("/api/tenant/catalog/products",new {Name="Aceite",UnitCode="l",BasePrice=2m,TaxPercentage=10m},HttpStatusCode.Created);
        var supplier=await Post("/api/tenant/parties/suppliers",new {Name="Proveedor medida",TaxId="SUP-M"},HttpStatusCode.Created);
        var client=await Post("/api/tenant/parties/clients",new {Name="Cliente medida",TaxId="CLI-M",Address="Calle 1"},HttpStatusCode.Created);
        var presentationPath=$"/api/tenant/catalog/products/{product}/presentations";
        var format=await Post(presentationPath,new {Name="Botella 850 ml",UnitCode="bottle",BaseQuantity=0.850m,Price=2m},HttpStatusCode.Created);
        object Receipt(decimal q,Guid? presentation=null)=>new {OperationId=Guid.NewGuid(),ProductId=product,SupplierId=supplier,Quantity=q,PresentationId=presentation};
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",Receipt(0.8501m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/receipts",Receipt(0.5m,format))).StatusCode);
        var lot=await Post(root+"/inventory/receipts",Receipt(0.850m));
        await Post(root+"/inventory/receipts",Receipt(2m,format));
        object Adjustment(decimal q)=>new {OperationId=Guid.NewGuid(),LotId=lot,Quantity=q,Reason="Recuento"};
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/inventory/adjustments",Adjustment(0.0001m))).StatusCode);
        await Post(root+"/inventory/adjustments",Adjustment(0.125m));
        object Order(decimal q)=>new {OperationId=Guid.NewGuid(),ClientId=client,Lines=new[]{new {ProductId=product,Quantity=q}}};
        Assert.Equal(HttpStatusCode.BadRequest,(await owner.PostAsJsonAsync(root+"/orders",Order(0.8501m))).StatusCode);
        await Post(root+"/orders",Order(0.850m));
        var page=(await owner.GetFromJsonAsync<ClickGest.Application.Features.Operations.PagedRows<ClickGest.Application.Features.Operations.StockLot>>(root+"/inventory/lots"))!;
        var row=Assert.Single(page.Rows);
        Assert.Equal("l",row.UnitCode);
        Assert.Equal(2.675m,row.OnHand);
        Assert.Equal(0.850m,row.Reserved);
        Assert.Equal(1.825m,row.Available);
    }

    private sealed record PresentationStatePage(PresentationStateRow[] Presentations);
    private sealed record PresentationStateRow(Guid Id,bool IsActive);
    private sealed record CatalogCreated(Guid Id);
    private sealed record CatalogTestProduct(Guid Id,string? Sku,decimal? TaxPercentage);
    private sealed record CatalogTestPage(CatalogTestProduct[] Products,int Total,int Used,int? Limit);

}
