using ClickGest.Shared.Extensions;
var builder = WebApplication.CreateBuilder(args);
builder.AddSharedSettings("Watchdog");

var connectionString = builder.Configuration.GetConnectionString("clickgest");

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Falta la cadena de conexión 'clickgest' en Configuration/Watchdog o en las variables de entorno.");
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
