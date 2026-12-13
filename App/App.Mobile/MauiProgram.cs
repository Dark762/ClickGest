using App.Shared.Services;
using Microsoft.Extensions.Logging;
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

        // The MAUI app must know the API URL to communicate with the backend.
        // Default to localhost — user can set via environment variable or config.
        var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "https://localhost:5001";
        builder.Services.AddHttpClient<CustomerApiClient>(client => client.BaseAddress = new Uri(apiBaseUrl));

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
