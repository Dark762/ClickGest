using App.Shared.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.ServiceDiscovery;
using MudBlazor.Services;

namespace App.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<MobileApp>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
            });

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddMudServices();

        // Aspire injects ApiBaseUrl with the API endpoint when the app is launched from
        // the AppHost. Standalone runs fall back to the API launch profile port.
        var apiBaseUrl = ResolveApiBaseUrl(builder.Configuration);

        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http => http.AddServiceDiscovery());
        builder.Services.AddHttpClient<CustomerApiClient>(client => client.BaseAddress = new Uri(apiBaseUrl));

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    private static string ResolveApiBaseUrl(IConfiguration configuration)
    {
        var configured = configuration["ApiBaseUrl"];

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
    }
}
