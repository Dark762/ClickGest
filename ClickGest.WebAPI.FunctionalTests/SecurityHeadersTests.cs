using System.Text.RegularExpressions;
using ClickGest.ServiceDefaults.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public class SecurityHeadersTests
{
    [Theory]
    [InlineData("Enforce")]
    [InlineData("ReportOnly")]
    public async Task Web_headers_match_the_unique_import_map_nonce(string mode)
    {
        await using var app = await StartAsync(true, mode);
        using var client = app.GetTestClient();
        var header = mode == "Enforce" ? "Content-Security-Policy" : "Content-Security-Policy-Report-Only";
        using var first = await client.GetAsync("/");
        using var second = await client.GetAsync("/");
        var policy = Assert.Single(first.Headers.GetValues(header));
        var nonce = Regex.Match(policy, "'nonce-([^']+)'").Groups[1].Value;
        Assert.Equal(32, Convert.FromBase64String(nonce).Length);
        Assert.Contains($"nonce=\"{nonce}\"", await first.Content.ReadAsStringAsync());
        Assert.DoesNotContain($"'nonce-{nonce}'", Assert.Single(second.Headers.GetValues(header)));
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.Contains("object-src 'none'", policy);
        Assert.DoesNotContain("'unsafe-inline'", policy.Split(';').Single(x => x.TrimStart().StartsWith("script-src ")));
        Assert.Equal("DENY", Assert.Single(first.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("nosniff", Assert.Single(first.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(first.Headers.CacheControl?.NoStore == true);
        if (mode == "ReportOnly")
            Assert.Equal("frame-ancestors 'none'", Assert.Single(first.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task Api_has_a_restrictive_policy_and_never_caches_api_responses()
    {
        await using var app = await StartAsync(false, "Enforce");
        using var client = app.GetTestClient();
        using var response = await client.GetAsync("/api/test");
        Assert.Contains("default-src 'none'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        Assert.Equal("strict-origin-when-cross-origin", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.True(response.Headers.Contains("Permissions-Policy"));
    }

    private static async Task<WebApplication> StartAsync(bool web, string mode)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Configuration["Security:CspMode"] = mode;
        var app = builder.Build();
        app.UseClickGestTrustedProxy();
        app.UseClickGestSecurityHeaders(web);
        app.MapGet("/", (HttpContext context) => Results.Content($"<html><script nonce=\"{HttpSecurity.Nonce(context)}\" type=\"importmap\">{{}}</script></html>", "text/html"));
        app.MapGet("/api/test", () => Results.Json(new { ok = true }));
        await app.StartAsync();
        return app;
    }
}
