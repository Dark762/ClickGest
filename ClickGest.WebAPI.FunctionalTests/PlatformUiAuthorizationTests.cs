using App.Shared.Services;
using Microsoft.AspNetCore.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class PlatformUiAuthorizationTests
{
    private sealed class ApiStub(AuthReply reply) : HttpMessageHandler
    {
        public HttpStatusCode AccessStatus { get; set; } = HttpStatusCode.Forbidden;
        public bool Offline { get; set; }
        public int AccessRequests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/auth/login":
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(reply) });
                case "/api/platform/access":
                    AccessRequests++;
                    Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
                    Assert.Equal(reply.AccessToken, request.Headers.Authorization?.Parameter);
                    if (Offline) throw new HttpRequestException("Offline");
                    return Task.FromResult(new HttpResponseMessage(AccessStatus));
                case "/api/auth/logout":
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
                default:
                    throw new InvalidOperationException("Unexpected API request");
            }
        }
    }

    [Fact]
    public async Task SharedUiPolicyDoesNotTrustOwnerAndFailsClosedWithoutServerApproval()
    {
        var user = new AuthUser(Guid.NewGuid(), "owner@example.com", "Company Owner");
        var tenant = new AuthTenant(Guid.NewGuid(), "Company", Guid.NewGuid(), "Owner",
            ["users.read", "roles.manage", "tenant.manage"]);
        var reply = new AuthReply(false, "test-access-token", DateTimeOffset.UtcNow.AddMinutes(10),
            "test-refresh-token", DateTimeOffset.UtcNow.AddDays(1), user, tenant, []);
        using var api = new ApiStub(reply);
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://clickgest.test/") };
        var session = new AuthSession(http, new VolatileSessionStore());
        await session.LoginAsync(user.Email, "fixture-only", null);
        var principal = (await session.GetAuthenticationStateAsync()).User;
        var handler = new PlatformAccessHandler(session);

        async Task<bool> Allowed(ClaimsPrincipal subject)
        {
            var requirement = new PlatformAccessRequirement();
            var context = new AuthorizationHandlerContext([requirement], subject, null);
            await handler.HandleAsync(context);
            return context.HasSucceeded;
        }

        Assert.False(await Allowed(principal));
        Assert.True(session.Has("users.read"));
        api.AccessStatus = HttpStatusCode.NoContent;
        Assert.False(await Allowed(principal));
        Assert.Equal(0, api.AccessRequests);

        var platformReply = reply with { Tenant = null, IsPlatformSession = true };
        using var platformApi = new ApiStub(platformReply) { AccessStatus = HttpStatusCode.NoContent };
        using var platformHttp = new HttpClient(platformApi) { BaseAddress = new Uri("https://clickgest.test/") };
        session = new AuthSession(platformHttp, new VolatileSessionStore());
        await session.LoginAsync(user.Email, "fixture-only", null);
        principal = (await session.GetAuthenticationStateAsync()).User;
        handler = new PlatformAccessHandler(session);
        Assert.False(session.Has("users.read"));
        Assert.Null(session.Tenant);
        Assert.True(await Allowed(principal));
        platformApi.AccessStatus = HttpStatusCode.Forbidden;
        Assert.False(await Allowed(principal));
        platformApi.AccessStatus = HttpStatusCode.NoContent;
        platformApi.Offline = true;
        Assert.False(await Allowed(principal));
        platformApi.Offline = false;
        int previous = platformApi.AccessRequests;
        await session.LogoutAsync();
        Assert.False(await Allowed(principal));
        Assert.Equal(previous, platformApi.AccessRequests);
    }

    [Fact]
    public async Task DashboardSectionsRequireTheirOwnPermissionsAndNeverTrustPlatformOrBilling()
    {
        var user=new AuthUser(Guid.NewGuid(),"dashboard@example.test","Dashboard Test");
        var tenant=new AuthTenant(Guid.NewGuid(),"Company",Guid.NewGuid(),"Custom",["inventory.read","orders.read","reports.read","delivery_notes.read"]);
        var reply=new AuthReply(false,"test-access-token",DateTimeOffset.UtcNow.AddMinutes(10),"test-refresh-token",DateTimeOffset.UtcNow.AddDays(1),user,tenant,[]);
        async Task<AuthSession> SessionFor(AuthReply value)
        {
            var http=new HttpClient(new ApiStub(value)){BaseAddress=new Uri("https://clickgest.test/")};
            var session=new AuthSession(http,new VolatileSessionStore());
            await session.LoginAsync(user.Email,"fixture-only",null);
            return session;
        }
        var limited=await SessionFor(reply);
        Assert.True(WorkspaceNavigation.ShowInventoryDashboard(limited));
        Assert.True(WorkspaceNavigation.ShowOrderDashboard(limited));
        Assert.False(WorkspaceNavigation.ShowSalesDashboard(limited));
        var sales=await SessionFor(reply with {Tenant=tenant with {Permissions=["reports.read","delivery_notes.read","collections.read"]}});
        Assert.True(WorkspaceNavigation.ShowSalesDashboard(sales));
        Assert.False(WorkspaceNavigation.ShowInventoryDashboard(sales));
        Assert.False(WorkspaceNavigation.ShowOrderDashboard(sales));
        var billing=await SessionFor(reply with {IsBillingOnly=true});
        Assert.False(WorkspaceNavigation.ShowSalesDashboard(billing));
        Assert.False(WorkspaceNavigation.ShowInventoryDashboard(billing));
        Assert.False(WorkspaceNavigation.ShowOrderDashboard(billing));
        var platform=await SessionFor(reply with {Tenant=null,IsPlatformSession=true});
        Assert.False(WorkspaceNavigation.ShowSalesDashboard(platform));
        Assert.False(WorkspaceNavigation.ShowInventoryDashboard(platform));
        Assert.False(WorkspaceNavigation.ShowOrderDashboard(platform));
    }
}
