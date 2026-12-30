using ClickGest.API.Authentication;
using ClickGest.Application;
using ClickGest.Application.Common;
using ClickGest.Infrastructure;
using ClickGest.Infrastructure.Errors;
using ClickGest.Infrastructure.Security;
using ClickGest.Shared.Extensions;
using ClickGest.ServiceDefaults.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using Serilog;
using System.Text;
using System.Threading.RateLimiting;

var migrate = args.Contains("--cg-migrate", StringComparer.Ordinal);
var initialize = args.Contains("--cg-init-db", StringComparer.Ordinal);
if (migrate && initialize) throw new ArgumentException("Selecciona solo un modo de migración.");
var builder = WebApplication.CreateBuilder(args.Where(x => x != "--cg-migrate" && x != "--cg-init-db").ToArray());

// -------------------------------------------------------------
// 1. CONFIGURACIONES Y SERVICIOS BASE (La Infraestructura Primero)
// -------------------------------------------------------------
builder.AddSharedSettings("API");
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

if (migrate || initialize)
{
    var cs = builder.Configuration.GetConnectionString("clickgest");
    if (string.IsNullOrWhiteSpace(cs)) throw new InvalidOperationException("Configura ConnectionStrings:clickgest.");
    try
    {
        var count = await ClickGest.Infrastructure.Persistence.PostgresMigrator.RunAsync(cs, initialize);
        Console.WriteLine($"Migraciones aplicadas: {count}.");
    }
    catch (Npgsql.PostgresException ex)
    {
        Console.Error.WriteLine($"Migración rechazada (SQLSTATE {ex.SqlState}). Revisa la copia de prueba; no se imprimen datos de la base.");
        Environment.ExitCode = 1;
    }
    return;
}

// Inicializa OpenTelemetry y crea el motor raíz de Health Checks (.AddHealthChecks)
builder.AddServiceDefaults();

// CORS por entorno: en Development se permiten los hosts locales conocidos; fuera de
// Development solo se aceptan los origenes configurados. Nunca AllowAnyOrigin.
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? Array.Empty<string>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AppCors", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins);
        }
        else if (builder.Environment.IsDevelopment())
        {
            policy.WithOrigins("http://localhost:5197", "https://localhost:7226");
        }
        else
        {
            policy.SetIsOriginAllowed(_ => false);
        }

        policy.AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

// -------------------------------------------------------------
// 2. REGISTRO DE CAPAS DE ARQUITECTURA
// -------------------------------------------------------------
builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddApplication();
builder.AddInfrastructure();
if(builder.Configuration.GetValue("Operations:InventoryAlertsEnabled",true))
    builder.Services.AddHostedService<ClickGest.API.Workers.InventoryAlertWorker>();
if(builder.Configuration.GetValue("Operations:AlertMailEnabled",true))
    builder.Services.AddHostedService<ClickGest.API.Workers.InventoryAlertMailWorker>(); // Aquí adentro se inyecta PostgreSQL + opciones JWT
builder.Services.AddSharedServices();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// -------------------------------------------------------------
// 3. AUTENTICACION Y AUTORIZACION
// -------------------------------------------------------------
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

// La configuracion se lee cuando se resuelve el esquema, no al registrar servicios.
// Asi los tests y el AppHost pueden inyectar la clave por configuracion.
builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
    {
        JwtOptions jwt = jwtOptions.Value;

        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "sub",
            RoleClaimType = "role"
        };

        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/problem+json";

                await context.Response.WriteAsJsonAsync(new ProblemDetails
                {
                    Status = StatusCodes.Status401Unauthorized,
                    Title = "No autenticado",
                    Detail = "Se requiere una sesion valida.",
                    Instance = context.Request.Path
                });
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    foreach (var permission in ClickGest.Domain.Constants.PermissionCodes.All)
        options.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().RequireAssertion(ctx =>
            ctx.Resource is HttpContext http &&
            http.RequestServices.GetRequiredService<ITenantContext>() is { IsResolved: true } tenant &&
            tenant.Permissions.Contains(permission, StringComparer.Ordinal)));
    options.AddPolicy("platform.admin", policy => policy.RequireAuthenticatedUser()
        .AddRequirements(new PlatformAdminRequirement()));
});
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, PlatformAdminHandler>();

builder.Services.AddScoped<TenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());

// Limita intentos abusivos en endpoints sensibles (login, refresh y onboarding).
// El limite se puede ajustar por entorno; por defecto 10 peticiones por minuto e IP.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("sensitive", httpContext =>
    {
        IConfiguration configuration = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        int permitLimit = configuration.GetValue("Authentication:RateLimit:PermitLimit", 10);

        string partitionKey = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
});

// -------------------------------------------------------------
// 4. CONFIGURACIÓN DE LOGS (Serilog)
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
app.UseClickGestTrustedProxy();
app.UseClickGestSecurityHeaders(web: false);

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
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseExceptionHandler();
app.UseRouting();
app.UseCors("AppCors");
app.UseAuthentication();
app.UseMiddleware<TenantContextMiddleware>();
app.UseRateLimiter();
app.UseAuthorization();

// -------------------------------------------------------------
// 5. MAPEO DE ENDPOINTS (El orden exacto de enrutamiento)
// -------------------------------------------------------------
app.MapDefaultEndpoints();
app.MapControllers();

app.Run();

// Exposed so WebApplicationFactory can boot the real pipeline in functional tests.
public partial class Program;
