using App.Shared.Services;
using Microsoft.AspNetCore.Components.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class WebSessionRestoreTests
{
    private sealed class Binding : IWebSessionBinding
    {
        public AuthSessionSnapshot? Snapshot { get; private set; }
        public Task<AuthSessionSnapshot?> RestoreAsync(Task<AuthenticationState>? hostState) => Task.FromResult(Snapshot);
        public Task EstablishAsync(AuthSessionSnapshot state)
        {
            Snapshot = state;
            state.WebExpiresAt = state.Current!.RefreshTokenExpiresAt;
            return Task.CompletedTask;
        }
        public void Invalidate(AuthSessionSnapshot state)
        {
            if (ReferenceEquals(state, Snapshot)) Snapshot = null;
        }
    }

    private sealed class Api(AuthReply reply) : HttpMessageHandler
    {
        public int Refreshes { get; private set; }
        public int Restores { get; private set; }
        public bool Revoked { get; set; }
        public string[]? Permissions { get; set; }
        public bool Offline { get; set; }
        public bool BillingOnly { get; set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            switch (request.RequestUri!.AbsolutePath)
            {
                case "/api/auth/login":
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(reply) });
                case "/api/auth/me":
                    Restores++;
                    if (Offline) throw new HttpRequestException("Offline");
                    return Task.FromResult(new HttpResponseMessage(Revoked ? HttpStatusCode.Unauthorized : HttpStatusCode.OK) {
                        Content=JsonContent.Create(new { UserId=reply.User.Id,reply.User.Email,reply.User.FullName,
                            TenantId=reply.Tenant?.Id,TenantName=reply.Tenant?.CommercialName,RoleId=reply.Tenant?.RoleId,
                            RoleName=reply.Tenant?.RoleName,Permissions=Permissions??reply.Tenant?.Permissions??[],reply.IsPlatformSession,reply.CanManageSubscription,IsBillingOnly=BillingOnly||reply.IsBillingOnly })
                    });
                case "/api/auth/refresh":
                    Refreshes++;
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(reply with
                        {
                            AccessToken = "rotated-access",
                            RefreshToken = "rotated-refresh",
                            AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10)
                        })
                    });
                case "/api/auth/logout":
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
                default:
                    throw new InvalidOperationException("Unexpected API request");
            }
        }
    }

    private static AuthReply Reply() => new(false, "fixture-access", DateTimeOffset.UtcNow.AddMinutes(10),
        "fixture-refresh", DateTimeOffset.UtcNow.AddDays(1),
        new AuthUser(Guid.NewGuid(), "owner@example.test", "Owner"),
        new AuthTenant(Guid.NewGuid(), "Company", Guid.NewGuid(), "Owner", ["users.read"]), []);

    private static AuthSession Circuit(HttpClient http, Binding binding) => new(http, new VolatileSessionStore(), binding);

    [Fact]
    public async Task ReloadRestoresUserAndTenantWithoutRotatingAValidAccessToken()
    {
        var reply = Reply();
        var binding = new Binding();
        using var api = new Api(reply);
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://clickgest.test/") };
        var first = Circuit(http, binding);
        await first.LoginAsync(reply.User.Email, "fixture-only", null);

        var reloaded = Circuit(http, binding);
        var principal = (await reloaded.GetAuthenticationStateAsync()).User;
        Assert.True(principal.Identity!.IsAuthenticated);
        Assert.Equal(reply.User.Id.ToString(), principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
        Assert.Equal(reply.Tenant!.Id, reloaded.Tenant!.Id);
        Assert.Equal(1, api.Restores);
        Assert.Equal(0, api.Refreshes);
    }

    [Fact]
    public async Task ReloadRestoresTenantlessPlatformSession()
    {
        var reply = Reply() with { Tenant = null, IsPlatformSession = true };
        var binding = new Binding();
        using var api = new Api(reply);
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://clickgest.test/") };
        await Circuit(http, binding).LoginAsync(reply.User.Email, "fixture-only", null);
        var reloaded = Circuit(http, binding);
        Assert.True((await reloaded.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
        Assert.True(reloaded.IsPlatformSession);
        Assert.Null(reloaded.Tenant);
        Assert.False(reloaded.Has("users.read"));
        Assert.Equal(1, api.Restores);
        await reloaded.LogoutAsync();
        Assert.Null(binding.Snapshot);
    }

    [Fact]
    public async Task TabsShareRotationAndLogoutInvalidatesExistingAndNewCircuits()
    {
        var reply = Reply();
        var binding = new Binding();
        using var api = new Api(reply);
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://clickgest.test/") };
        var first = Circuit(http, binding);
        await first.LoginAsync(reply.User.Email, "fixture-only", null);
        binding.Snapshot!.Current = reply with { AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1) };

        var second = Circuit(http, binding);
        var third = Circuit(http, binding);
        var states = await Task.WhenAll(second.GetAuthenticationStateAsync(), third.GetAuthenticationStateAsync());
        Assert.All(states, state => Assert.True(state.User.Identity!.IsAuthenticated));
        Assert.Equal(1, api.Refreshes);

        await second.LogoutAsync();
        Assert.False((await first.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
        Assert.False((await third.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
        Assert.False((await Circuit(http, binding).GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
    }

    [Fact]
    public async Task RevokedApiSessionCannotBeRestored()
    {
        var reply = Reply();
        var binding = new Binding();
        using var api = new Api(reply);
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://clickgest.test/") };
        await Circuit(http, binding).LoginAsync(reply.User.Email, "fixture-only", null);
        api.Revoked = true;
        Assert.False((await Circuit(http, binding).GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
        Assert.Null(binding.Snapshot);
    }

    [Fact]
    public async Task NoSessionHandleDoesNotAuthenticate()
    {
        var binding = new Binding();
        using var api = new Api(Reply());
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://clickgest.test/") };
        Assert.False((await Circuit(http, binding).GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
        Assert.Equal(0, api.Refreshes);
        Assert.Equal(0, api.Restores);
    }

    [Fact]
    public async Task MenuFollowsCurrentServerPermissionsAndRevocation()
    {
        var reply = Reply();
        var binding = new Binding();
        using var api = new Api(reply);
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://clickgest.test/") };
        var session = Circuit(http, binding);
        await session.LoginAsync(reply.User.Email, "fixture-only", null);
        Assert.False(WorkspaceNavigation.ShowCatalog(session));
        Assert.True(WorkspaceNavigation.ShowTeam(session));
        api.Permissions = ["catalog.read"];
        Assert.True(await session.RefreshAccessAsync());
        Assert.True(WorkspaceNavigation.ShowCatalog(session));
        Assert.False(WorkspaceNavigation.ShowTeam(session));
        api.Offline = true;
        Assert.False(await session.RefreshAccessAsync());
        Assert.True(WorkspaceNavigation.ShowCatalog(session));
        api.Offline = false;
        api.BillingOnly = true;
        Assert.True(await session.RefreshAccessAsync());
        Assert.False(WorkspaceNavigation.ShowCatalog(session));
        Assert.False(WorkspaceNavigation.ShowPersonal(session));
        api.Revoked = true;
        Assert.False(await session.RefreshAccessAsync());
        Assert.Null(binding.Snapshot);
        Assert.False((await session.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
    }
}
