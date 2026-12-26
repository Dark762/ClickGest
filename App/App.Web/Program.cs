using ClickGest.Shared.Extensions;
using App.Shared.Services;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddSharedSettings("Web");

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    .AddInteractiveWebAssemblyComponents();

builder.Services.AddMudServices();
builder.Services.AddSingleton(new AppearancePlatform("web"));
builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options => { options.LoginPath = "/login"; options.Cookie.HttpOnly = true; options.Cookie.SecurePolicy = CookieSecurePolicy.Always; });
builder.Services.AddAuthorization(options => options.AddPolicy(PlatformAccessRequirement.PolicyName, policy =>
    policy.RequireAuthenticatedUser().AddRequirements(new PlatformAccessRequirement())));
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, PlatformAccessHandler>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<ISessionStore, VolatileSessionStore>();
builder.Services.AddHttpClient("ClickGest", c => c.BaseAddress = new Uri(builder.Configuration["ApiBaseUrl"] ?? "http://api"));
builder.Services.AddScoped(sp => new AuthSession(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ClickGest"), sp.GetRequiredService<ISessionStore>()));
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<AuthSession>());
builder.Services.AddHttpClient<App.Shared.Services.CustomerApiClient>(client =>
    client.BaseAddress = new Uri("http://api"));

var app = builder.Build();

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

app.MapRazorComponents<App.Web.Components.Host>()
    .AddInteractiveServerRenderMode()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(
        typeof(App.Shared._Imports).Assembly,
        typeof(App.Web.Client._Imports).Assembly);

app.Run();
