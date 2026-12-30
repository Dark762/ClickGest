using ClickGest.Shared.Extensions;
using ClickGest.ServiceDefaults.Security;
using App.Shared.Services;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor.Services;
using App.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);
builder.AddSharedSettings("Web");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();

builder.Services.AddMudServices();
builder.Services.AddSingleton(new AppearancePlatform("web"));
builder.Services.AddSingleton(new NativeWebPortal());
builder.Services.AddSingleton(new ClientReleaseIdentity("web", builder.Environment.IsDevelopment() ? "qa" : "stable", builder.Configuration["ClientReleaseVersion"] ?? "1.0.0"));
builder.Services.AddSingleton<NativeWindowsDownloads>();
builder.Services.AddSingleton(sp => new ApplicationDownloads(() => sp.GetRequiredService<NativeWindowsDownloads>().Resolve()?.Info));
builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.Cookie.Name = "__Host-ClickGest.Session";
        options.Cookie.Path = "/";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.SlidingExpiration = false;
        options.Events.OnValidatePrincipal = async context =>
        {
            var registry = context.HttpContext.RequestServices.GetRequiredService<WebSessionRegistry>();
            if (registry.Resolve(context.Principal) is null)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });
builder.Services.AddAuthorization(options => options.AddPolicy(PlatformAccessRequirement.PolicyName, policy =>
    policy.RequireAuthenticatedUser().AddRequirements(new PlatformAccessRequirement())));
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, PlatformAccessHandler>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<ISessionStore, VolatileSessionStore>();
JournalDataProtection.Configure(builder.Services, builder.Configuration);
builder.Services.AddScoped<IOperationJournal,WebOperationJournal>();
builder.Services.AddSingleton<WebSessionRegistry>();
builder.Services.AddScoped<IWebSessionBinding, WebSessionBinding>();
builder.Services.AddHttpClient("ClickGest", c => c.BaseAddress = new Uri(builder.Configuration["ApiBaseUrl"] ?? "http://api"));
builder.Services.AddScoped(sp => new AuthSession(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ClickGest"), sp.GetRequiredService<ISessionStore>(), sp.GetRequiredService<IWebSessionBinding>(), sp.GetRequiredService<AppearancePlatform>(), sp.GetRequiredService<Microsoft.JSInterop.IJSRuntime>()));
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<AuthSession>());
builder.Services.AddHttpClient<App.Shared.Services.CustomerApiClient>(client =>
    client.BaseAddress = new Uri("http://api"));

var app = builder.Build();
app.UseClickGestTrustedProxy();
app.UseClickGestSecurityHeaders(web: true);

app.MapDefaultEndpoints();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();

// Installer delivery is separate from public static assets. No request-derived path or redirect.
app.MapGet(NativeWindowsDownloads.DownloadRoute, (HttpContext context, NativeWindowsDownloads downloads, WebSessionRegistry registry) =>
{
    context.Response.Headers.CacheControl = "private, no-store";
    if (registry.Resolve(context.User) is null) return Results.Unauthorized();
    var package = downloads.Resolve();
    if (package is null) return Results.NotFound();
    if (package.LocalPath is { } localPath)
        return Results.File(localPath, "application/zip", NativeWindowsDownloads.TestFileName, enableRangeProcessing: true);
    return Results.Redirect(package.ReleaseUri!.AbsoluteUri);
}).RequireAuthorization();

// The grant is random, single-use, short-lived, and generated only after API login.
app.MapPost("/session/establish", async (HttpContext context, WebSessionGrant request, WebSessionRegistry registry) =>
{
    context.Response.Headers.CacheControl = "no-store";
    if (!context.Request.IsHttps ||
        context.Request.Headers["X-ClickGest-Session"] != "1" ||
        !Uri.TryCreate(context.Request.Headers.Origin.ToString(), UriKind.Absolute, out var origin) ||
        !string.Equals(origin.Scheme, context.Request.Scheme, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(origin.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase))
        return Results.BadRequest();

    var entry = registry.ConsumeGrant(request.Grant);
    if (entry is null) return Results.Unauthorized();
    var identity = new ClaimsIdentity(new[]
    {
        new Claim(ClaimTypes.NameIdentifier, entry.UserId.ToString()),
        new Claim(WebSessionRegistry.SessionClaim, entry.Id)
    }, CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
        new AuthenticationProperties { IsPersistent = false, ExpiresUtc = entry.ExpiresAt, AllowRefresh = false });
    return Results.NoContent();
}).AllowAnonymous();

app.MapRazorComponents<App.Web.Components.Host>()
    .AddInteractiveServerRenderMode(options => options.ContentSecurityFrameAncestorsPolicy = "'none'")
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(
        typeof(App.Shared._Imports).Assembly,
        typeof(App.Web.Client._Imports).Assembly)
    // Only the non-prerendered shell is public. AuthorizeRouteView and the API
    // enforce the user/tenant/permission policy inside the interactive circuit.
    .AllowAnonymous();

app.Run();
