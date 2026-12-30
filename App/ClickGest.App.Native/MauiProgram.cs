using Microsoft.AspNetCore.Components.Authorization;
using global::App.Shared.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.ApplicationModel;
using MudBlazor.Services;

namespace ClickGest.App.Native;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<NativeApp>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddMudServices();
        builder.Services.AddSingleton(new AppearancePlatform(
            DeviceInfo.Idiom == DeviceIdiom.Desktop || DeviceInfo.Platform == DevicePlatform.WinUI ||
            DeviceInfo.Platform == DevicePlatform.MacCatalyst ? "desktop" : "mobile",
            DeviceInfo.Platform == DevicePlatform.WinUI ? "Windows" : DeviceInfo.Platform == DevicePlatform.MacCatalyst ? "macOS" :
            DeviceInfo.Platform == DevicePlatform.Android ? "Android" : DeviceInfo.Platform == DevicePlatform.iOS ? "iOS" : null));

        var webOrigin = builder.Configuration["ClickGestWebBaseUrl"] ??
            typeof(MauiProgram).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
                .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(x => x.Key == "ClickGestWebBaseUrl")?.Value;
#if DEBUG || CLICKGEST_TEST_INSTALLER
        if (string.IsNullOrWhiteSpace(webOrigin) && DeviceInfo.Platform == DevicePlatform.WinUI)
            webOrigin = "https://localhost:7226/";
#endif
        builder.Services.AddSingleton(new NativeWebPortal(webOrigin, uri =>
            Microsoft.Maui.ApplicationModel.Browser.Default.OpenAsync(uri, Microsoft.Maui.ApplicationModel.BrowserLaunchMode.External)));
        builder.Services.AddSingleton(new ApplicationDownloads());
#if DEBUG || CLICKGEST_TEST_INSTALLER
        const string releaseChannel = "qa";
#else
        const string releaseChannel = "stable";
#endif
        var releasePlatform = DeviceInfo.Platform == DevicePlatform.WinUI ? "windows" :
            DeviceInfo.Platform == DevicePlatform.Android ? "android" : "unsupported";
        Func<Task<bool>>? openUpdate = null;
        if (releaseChannel == "stable" && releasePlatform == "windows" && NativeWebPortal.ValidateOrigin(webOrigin) is { } portalOrigin)
            openUpdate = () => Microsoft.Maui.ApplicationModel.Browser.Default.OpenAsync(new Uri(portalOrigin,"/settings/downloads"), BrowserLaunchMode.External);
        if (releaseChannel == "stable" && releasePlatform == "android")
            openUpdate = () => Microsoft.Maui.ApplicationModel.Browser.Default.OpenAsync(new Uri("https://play.google.com/store/apps/details?id=com.clickgest.mobile"), BrowserLaunchMode.External);
        builder.Services.AddSingleton(new ClientReleaseIdentity(releasePlatform,releaseChannel,BuildMetadata("ClickGestReleaseVersion") ?? AppInfo.Current.VersionString,openUpdate));

        // Aspire injects ApiBaseUrl with the API endpoint when the app is launched from
        // the AppHost. Standalone runs fall back to the API launch profile port. The
        // endpoint is a full URL, so service discovery is not required on the device.
        var apiBaseUrl = ResolveApiBaseUrl(builder.Configuration);

        builder.Services.AddHttpClient<CustomerApiClient>(client => client.BaseAddress = new Uri(apiBaseUrl));
        builder.Services.AddAuthorizationCore(options => options.AddPolicy(PlatformAccessRequirement.PolicyName, policy =>
            policy.RequireAuthenticatedUser().AddRequirements(new PlatformAccessRequirement())));
        builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, PlatformAccessHandler>();
        builder.Services.AddCascadingAuthenticationState();
        builder.Services.AddScoped<ISessionStore, MauiSessionStore>();
        builder.Services.AddScoped<IOperationJournal,MauiOperationJournal>();
        builder.Services.AddScoped(_ => new NativeCatalogCache(Path.Combine(Microsoft.Maui.Storage.FileSystem.CacheDirectory, "cg-catalog-v1.bin")));
        builder.Services.AddHttpClient("ClickGest", client => client.BaseAddress = new Uri(apiBaseUrl));
        builder.Services.AddScoped(sp => new AuthSession(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ClickGest"), sp.GetRequiredService<ISessionStore>(), platform: sp.GetRequiredService<AppearancePlatform>(), nativeCatalogCache: sp.GetRequiredService<NativeCatalogCache>()));
        builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<AuthSession>());

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    private static string? BuildMetadata(string key) => typeof(MauiProgram).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute),false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>().FirstOrDefault(x=>x.Key==key)?.Value;

    private static string ResolveApiBaseUrl(IConfiguration configuration)
    {
#if CLICKGEST_TEST_INSTALLER
        // Windows connects directly; Android uses an explicit adb reverse over USB.
        // No LAN/public binding or certificate-validation bypass is required.
        return "http://127.0.0.1:5073/";
#else
        var configured = configuration["ApiBaseUrl"] ?? BuildMetadata("ClickGestApiBaseUrl");

        if (string.IsNullOrWhiteSpace(configured))
        {
            return DeviceInfo.Platform == DevicePlatform.Android
                ? "http://10.0.2.2:5073"
                : "http://localhost:5073";
        }

        // The Android emulator reaches the host through 10.0.2.2, not localhost.
        if (DeviceInfo.Platform == DevicePlatform.Android)
        {
            return configured
                .Replace("://localhost", "://10.0.2.2", StringComparison.OrdinalIgnoreCase)
                .Replace("://127.0.0.1", "://10.0.2.2", StringComparison.OrdinalIgnoreCase);
        }

        return configured;
#endif
    }
}
