using App.Shared.Services;
using App.Web.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using System.Net;
using System.Net.Http.Json;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class NativeChannelTests
{
    [Theory]
    [InlineData("http://example.test/")]
    [InlineData("https://user:pass@example.test/")]
    [InlineData("https://example.test/path")]
    [InlineData("https://example.test/?token=secret")]
    [InlineData("https://example.test/#secret")]
    [InlineData("file:///tmp/portal")]
    [InlineData("")]
    public void PortalRejectsUntrustedOrNonOriginUrls(string url)
        => Assert.Null(NativeWebPortal.ValidateOrigin(url));

    [Fact]
    public async Task PortalOpensOnlyFixedWebRoutesWithoutSessionTokens()
    {
        Uri? opened = null;
        var portal = new NativeWebPortal("https://example.test/", uri =>
        {
            opened = uri;
            return Task.FromResult(true);
        });
        Assert.True(await portal.OpenAsync(WebPortalDestination.Subscription));
        Assert.Equal("https://example.test/settings/subscription", opened!.AbsoluteUri);
        Assert.True(await portal.OpenAsync(WebPortalDestination.Invitation));
        Assert.Equal("https://example.test/login", opened!.AbsoluteUri);
        Assert.False(await new NativeWebPortal().OpenAsync(WebPortalDestination.Register));
    }

    [Theory]
    [InlineData(false, false, "/main")]
    [InlineData(false, true, "/settings/subscription")]
    [InlineData(true, false, "/admin/platform")]
    public void RestoredSessionRoutesByScope(bool platform, bool billing, string route)
        => Assert.Equal(route, NativeWebPortal.AuthenticatedRoute(platform, billing));

    [Fact]
    public void RegistrationBillingAndInvitationAreWebOnlyButLoginAndRecoveryAreNot()
    {
        Assert.Equal(WebPortalDestination.Register, NativeWebPortal.Restriction(typeof(App.Shared.Pages.Public.Customers.Create))!.Destination);
        Assert.Equal(WebPortalDestination.Subscription, NativeWebPortal.Restriction(typeof(App.Shared.Pages.Private.Subscription))!.Destination);
        Assert.Equal(WebPortalDestination.Invitation, NativeWebPortal.Restriction(typeof(App.Shared.Pages.Public.AcceptInvitation))!.Destination);
        Assert.Equal(WebPortalDestination.Downloads, NativeWebPortal.Restriction(typeof(App.Shared.Pages.Private.Downloads))!.Destination);
        Assert.Equal(WebPortalDestination.ResetPassword, NativeWebPortal.Restriction(typeof(App.Shared.Pages.Public.ResetPassword))!.Destination);
        Assert.Null(NativeWebPortal.Restriction(typeof(App.Shared.Pages.Public.Login)));
        Assert.Null(NativeWebPortal.Restriction(typeof(App.Shared.Pages.Public.Recovery)));
    }

    private sealed class MemoryStore(string? token) : ISessionStore
    {
        public string? Token { get; private set; } = token;
        public Task<string?> ReadAsync() => Task.FromResult(Token);
        public Task WriteAsync(string? refreshToken) { Token = refreshToken; return Task.CompletedTask; }
    }

    private sealed class RefreshApi(HttpStatusCode status, AuthReply reply, bool offline) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/api/auth/refresh", request.RequestUri!.AbsolutePath);
            Calls++;
            if (offline) throw new HttpRequestException("Offline");
            return Task.FromResult(new HttpResponseMessage(status) { Content = JsonContent.Create(reply) });
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, false, true, "rotated")]
    [InlineData(HttpStatusCode.Unauthorized, false, false, null)]
    [InlineData(HttpStatusCode.OK, true, false, "original")]
    public async Task NativeSessionRestoresOrHandlesExpiredAndOfflineTokens(HttpStatusCode status, bool offline, bool authenticated, string? expectedToken)
    {
        var user = new AuthUser(Guid.NewGuid(), "test@example.test", "Test");
        var tenant = new AuthTenant(Guid.NewGuid(), "Company", Guid.NewGuid(), "Owner", ["catalog.read"]);
        var reply = new AuthReply(false, "access", DateTimeOffset.UtcNow.AddMinutes(10), "rotated", DateTimeOffset.UtcNow.AddDays(1), user, tenant, []);
        var store = new MemoryStore("original");
        using var api = new RefreshApi(status, reply, offline);
        using var http = new HttpClient(api) { BaseAddress = new Uri("https://api.example.test/") };
        var session = new AuthSession(http, store);
        Assert.Equal(authenticated, (await session.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
        Assert.Equal(expectedToken, store.Token);
        Assert.Equal(1, api.Calls);
    }

    private sealed class TestHost(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "ClickGest.Test";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public void DevelopmentInstallerIsNeverAvailableInProduction()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, NativeWindowsDownloads.TestFileName), "test-only");
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NativeDownloads:Windows:DevelopmentDirectory"] = folder.FullName
            }).Build();
            Assert.True(new NativeWindowsDownloads(config, new TestHost("Development")).Resolve()!.Info.IsTest);
            Assert.Null(new NativeWindowsDownloads(config, new TestHost("Production")).Resolve());
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData("https://downloads.example.test/clickgest.msix", true)]
    [InlineData("https://downloads.example.test/clickgest.appinstaller", true)]
    [InlineData("http://downloads.example.test/clickgest.msix", false)]
    [InlineData("https://localhost/clickgest.msix", false)]
    [InlineData("https://downloads.example.test/clickgest.exe", false)]
    [InlineData("https://downloads.example.test/clickgest.zip?secret=x", false)]
    public void ProductionDownloadRequiresTrustedHttpsPackageAndVersionedMetadata(string url, bool valid)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["NativeDownloads:Windows:ReleaseUrl"] = url,
            ["NativeDownloads:Windows:Version"] = "1.0.0",
            ["NativeDownloads:Windows:Sha256"] = new string('A', 64)
        }).Build();
        var result = new NativeWindowsDownloads(config, new TestHost("Production")).Resolve();
        Assert.Equal(valid, result is not null);
        if (result is not null)
        {
            Assert.False(result.Info.IsTest);
            Assert.Null(result.LocalPath);
            Assert.Equal(url, result.ReleaseUri!.AbsoluteUri);
        }
        config["NativeDownloads:Windows:Sha256"] = "invalid";
        Assert.Null(new NativeWindowsDownloads(config, new TestHost("Production")).Resolve());
    }
}
