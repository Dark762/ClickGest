using ClickGest.Application;
using ClickGest.Infrastructure;
using ClickGest.Infrastructure.Errors;
using ClickGest.Shared.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// -------------------------------------------------------------
// 1. CONFIGURACIONES Y SERVICIOS BASE (La Infraestructura Primero)
// -------------------------------------------------------------
builder.AddSharedSettings();

// Inicializa OpenTelemetry y crea el motor raíz de Health Checks (.AddHealthChecks)
builder.AddServiceDefaults();


// Configura las políticas de acceso CORS para evitar bloqueos en el navegador

builder.Services.AddCors(options =>
{
    options.AddPolicy("HealthCheckCorsPolicy", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});


// -------------------------------------------------------------
// 2. REGISTRO DE CAPAS DE ARQUITECTURA
// -------------------------------------------------------------
builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddApplication();
builder.AddInfrastructure(); // Aquí adentro se inyecta PostgreSQL
builder.Services.AddSharedServices();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// -------------------------------------------------------------
// 3. CONFIGURACIÓN DE LOGS (Serilog)
// -------------------------------------------------------------
string seqUrl = builder.Configuration.GetConnectionString("seq") ?? "http://localhost:5341";

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/error-.txt", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
    .WriteTo.Seq(seqUrl)
    .CreateLogger();

builder.Host.UseSerilog();

Dapper.DefaultTypeMap.MatchNamesWithUnderscores = true;

// =============================================================
// CONSTRUCCIÓN DEL PIPELINE DE LA APLICACIÓN
// =============================================================
var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference("/docs", options =>
    {
        options.WithTitle("API ClickGest").EnableDarkMode().WithTheme(ScalarTheme.Purple);
    });
}

// Local Aspire service-to-service traffic uses HTTP. Redirecting it to HTTPS would
// require every client (web, MAUI) to trust the development certificate, so the
// redirect is only enabled outside Development.
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseExceptionHandler();
app.UseCors("HealthCheckCorsPolicy"); // Activamos CORS antes de los endpoints
app.UseAuthorization();

// -------------------------------------------------------------
// 4. MAPEO DE ENDRPOINTS (El orden exacto de enrutamiento)
// -------------------------------------------------------------

// MAPEO DE LA UI PRIMERO: Registra el panel visual y despierta el almacenamiento en memoria

// MAPEO DE LOS ENDPOINTS BASE SEGUNDO: Expone las rutas de datos crudos (/health y /alive)
app.MapDefaultEndpoints();

app.MapControllers();

app.Run();
