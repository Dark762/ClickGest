using ClickGest.Shared.Extensions;
using Aspire.Hosting;
using Microsoft.Extensions.Configuration;

var builder = DistributedApplication.CreateBuilder(args);
builder.Configuration.AddSharedSettings(builder.Environment, "AppHost");

// PostgreSQL is external (local service or managed server). The connection string is
// read from ConnectionStrings:clickgest in the homologated AppHost settings.
// See ClickGest.Shared/Configuration/AppHost and README.md for the expected format.
if (string.IsNullOrWhiteSpace(builder.Configuration["ConnectionStrings:clickgest"]))
{
    throw new InvalidOperationException(
        "ConnectionStrings:clickgest no esta configurado para AppHost. " +
        "Define la cadena en ClickGest.Shared/Configuration/AppHost/appsettings.json, " +
        "ejecuta scripts/postgres-local.ps1 settings o usa la variable de entorno " +
        "ConnectionStrings__clickgest.");
}

var clickgestDb = builder.AddConnectionString("clickgest");

var api = builder.AddProject<Projects.ClickGest_API>("api")
    .WithReference(clickgestDb);

builder.AddProject<Projects.App_Web>("app-web")
    .WithReference(api);

// The MAUI app is optional: it requires the MAUI workloads and, for Android, a running
// emulator. Keeping it opt-in avoids slowing down the API/web development loop.
if (builder.Configuration.GetValue("ClickGest:Maui:Enabled", false))
{
    AddMauiResources(builder, api);
}

builder.Build().Run();

static void AddMauiResources(IDistributedApplicationBuilder builder, IResourceBuilder<ProjectResource> api)
{
    var mauiApp = builder.AddMauiProject("app-mobile", @"..\App\App.Mobile\App.Mobile.csproj");

    // The API is reached over HTTP in local development. The Android emulator cannot
    // resolve "localhost" to the host machine, so MauiProgram rewrites the host to
    // 10.0.2.2 at runtime.
    var apiEndpoint = api.GetEndpoint("http");

    if (OperatingSystem.IsWindows())
    {
        mauiApp.AddWindowsDevice()
            .WithReference(api)
            .WithEnvironment("ApiBaseUrl", apiEndpoint);
    }

    if (OperatingSystem.IsMacOS())
    {
        mauiApp.AddMacCatalystDevice()
            .WithReference(api)
            .WithEnvironment("ApiBaseUrl", apiEndpoint);

        mauiApp.AddiOSSimulator()
            .WithReference(api)
            .WithEnvironment("ApiBaseUrl", apiEndpoint);
    }

    if (builder.Configuration.GetValue("ClickGest:Maui:EnableAndroidEmulator", false))
    {
        var android = mauiApp.AddAndroidEmulator()
            .WithReference(api)
            .WithEnvironment("ApiBaseUrl", apiEndpoint);

        // Dev tunnels are only needed for telemetry from an emulator/device and for
        // reaching the services from outside the host. They are opt-in because they
        // expose the endpoint outside the machine.
        if (builder.Configuration.GetValue("ClickGest:Maui:EnableDevTunnels", false))
        {
            android.WithOtlpDevTunnel();
        }
    }
}
