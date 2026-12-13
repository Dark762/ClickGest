var builder = DistributedApplication.CreateBuilder(args);

var clickgestDb = builder.AddConnectionString("clickgest");

var api = builder.AddProject<Projects.ClickGest_API>("api")
    .WithReference(clickgestDb)
    .WithEndpoint("https", e => e.Port = 5001);

var devTunnel = builder.AddDevTunnel("devtunnel-public")
    .WithAnonymousAccess()
    .WithReference(api.GetEndpoint("https"));

var mauiApp = builder.AddMauiProject("app-mobile", @"..\App\App.Mobile\App.Mobile.csproj");

mauiApp.AddWindowsDevice()
    .WithReference(api);

mauiApp.AddAndroidEmulator()
    .WithOtlpDevTunnel()
    .WithReference(api, devTunnel);

mauiApp.AddiOSSimulator()
    .WithOtlpDevTunnel()
    .WithReference(api, devTunnel);

builder.AddProject<Projects.App_Web>("app-web")
    .WithReference(api);

builder.Build().Run();
