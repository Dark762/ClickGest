using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace ClickGest.ServiceDefaults.Security;

/// <summary>HTTP hardening shared by the public web host and the API.</summary>
public static class HttpSecurity
{
    private static readonly object NonceKey = new();
    public static string? Nonce(HttpContext? context) =>
        context is not null && context.Items.TryGetValue(NonceKey, out var value) ? value as string : null;

    // Trust only explicitly configured proxy IPs. Never accept arbitrary forwarded headers.
    public static WebApplication UseClickGestTrustedProxy(this WebApplication app)
    {
        var addresses = app.Configuration.GetSection("Security:TrustedProxies").Get<string[]>() ?? [];
        if (addresses.Length == 0) return app;
        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1
        };
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var address in addresses)
        {
            if (!IPAddress.TryParse(address, out var ip))
                throw new InvalidOperationException("Security:TrustedProxies must contain explicit IP addresses.");
            options.KnownProxies.Add(ip);
        }
        app.UseForwardedHeaders(options);
        return app;
    }

    public static WebApplication UseClickGestSecurityHeaders(this WebApplication app, bool web)
    {
        var mode = app.Configuration["Security:CspMode"] ?? (app.Environment.IsProduction() ? "Enforce" : "ReportOnly");
        if (web && mode is not ("Enforce" or "ReportOnly"))
            throw new InvalidOperationException("Security:CspMode must be Enforce or ReportOnly.");

        var enforce = mode == "Enforce";
        var development = app.Environment.IsDevelopment();
        app.Use(async (context, next) =>
        {
            // Generated per HTTP response, including the initial static SSR import map.
            var nonce = web ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) : null;
            if (nonce is not null) context.Items[NonceKey] = nonce;

            context.Response.OnStarting(() =>
            {
                var h = context.Response.Headers;
                h["X-Content-Type-Options"] = "nosniff";
                h["X-Frame-Options"] = "DENY";
                h["Referrer-Policy"] = "strict-origin-when-cross-origin";
                h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
                var html = context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;
                if (web)
                {
                    if (html && !context.Request.Path.Equals("/offline.html", StringComparison.OrdinalIgnoreCase))
                        h.CacheControl = "no-store";
                    if (context.Request.Path.StartsWithSegments("/session"))
                        h.CacheControl = "no-store";

                    // Blazor/MudBlazor render dynamic style elements and attributes.
                    // Limit unsafe-inline to styles; inline scripts need the per-response nonce.
                    var websocket = WebSocketOrigin(context.Request);
                    var policy = "default-src 'self'; base-uri 'self'; object-src 'none'; " +
                        "frame-ancestors 'none'; form-action 'self'; " +
                        $"script-src 'self' 'nonce-{nonce}' 'wasm-unsafe-eval'; script-src-attr 'none'; " +
                        "style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data: blob:; " +
                        $"connect-src 'self'{websocket}; worker-src 'self' blob:; frame-src 'self' blob:; " +
                        "media-src 'self' blob:; manifest-src 'self'";
                    // Report-only never replaces the enforced anti-framing baseline.
                    if (enforce) h["Content-Security-Policy"] = policy;
                    else
                    {
                        h["Content-Security-Policy"] = "frame-ancestors 'none'";
                        h["Content-Security-Policy-Report-Only"] = policy;
                    }
                }
                else
                {
                    // Scalar in Development is an interactive diagnostic page, not the REST API.
                    if (!(development && (context.Request.Path.StartsWithSegments("/docs") ||
                                          context.Request.Path.StartsWithSegments("/openapi"))))
                        h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
                    if (context.Request.Path.StartsWithSegments("/api"))
                        h.CacheControl = "no-store";
                }
                return Task.CompletedTask;
            });
            await next(context);
        });
        return app;
    }

    private static string WebSocketOrigin(HttpRequest request)
    {
        // Use the effective, parsed request origin. Do not permit arbitrary ws:/wss: origins.
        var scheme = request.IsHttps ? "wss" : "ws";
        return Uri.TryCreate($"{scheme}://{request.Host.ToUriComponent()}", UriKind.Absolute, out var origin)
            && !string.IsNullOrEmpty(origin.Host) && string.IsNullOrEmpty(origin.UserInfo)
            && origin.AbsolutePath == "/" && string.IsNullOrEmpty(origin.Query) && string.IsNullOrEmpty(origin.Fragment)
            ? $" {scheme}://{origin.Authority}" : "";
    }
}
