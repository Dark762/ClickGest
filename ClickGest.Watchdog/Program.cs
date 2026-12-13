var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("clickgest");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Falta la cadena de conexión 'clickgest' en el archivo appsettings.json del Watchdog.");
}

// 2. Registrar el motor visual y el storage persistente
builder.Services.AddHealthChecksUI()
               .AddPostgreSqlStorage(connectionString);

var app = builder.Build();


app.UseStaticFiles();


app.MapHealthChecksUI(options =>
{
    options.UIPath = "/monitor";
});

app.Run();
