using ClickGest.Application.Common;
using ClickGest.Domain.Interfaces;
using ClickGest.Infrastructure.Persistence;
using ClickGest.Infrastructure.Persistence.Context;
using ClickGest.Infrastructure.Persistence.Dapper;
using ClickGest.Infrastructure.Security;
using ClickGest.Shared.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;


namespace ClickGest.Infrastructure
{
    public static class DependencyInjection
    {
        public static IHostApplicationBuilder AddInfrastructure(this IHostApplicationBuilder builder)
        {
            // Aspire resolves the connection string from ConnectionStrings:clickgest
            // (User Secrets / environment variables) and wires telemetry and health checks.
            // NOTE: services.AddNpgsqlDataSource("clickgest") would bind to the Npgsql
            // package overload that treats the argument as a literal connection string.
            // Administrative SQL sessions use Madrid by default, but application
            // sessions stay in UTC (including pooled connections and interval arithmetic).
            var connectionString = builder.Configuration.GetConnectionString("clickgest");
            if (!string.IsNullOrWhiteSpace(connectionString))
                builder.Configuration["ConnectionStrings:clickgest"] = PostgresSession.ForBackend(connectionString);

            builder.AddNpgsqlDataSource("clickgest");

            builder.Services.AddSingleton<IDbConnectionFactory>(sp =>
            {
                var dataSource = sp.GetRequiredService<NpgsqlDataSource>();
                return new NpgsqlConnectionFactory(dataSource);
            });
            builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
            builder.Services.AddScoped<ITenantRepository, TenantRepository>();
            builder.Services.AddScoped<IUserRepository, UserRepository>();
            builder.Services.AddScoped<ITenantUserRepository, TenantUserRepository>();
            builder.Services.AddScoped<IRoleRepository, RoleRepository>();
            builder.Services.AddScoped<IAuditLogRepository, AuditLogRepository>();
            builder.Services.AddScoped<IUserSessionRepository, UserSessionRepository>();

            builder.Services.AddScoped<ClickGest.Application.Features.Operations.IOperationsStore, OperationsStore>();
            builder.Services.AddScoped<ClickGest.Application.Features.Catalog.ICatalogStore, CatalogStore>();
            builder.Services.AddScoped<ClickGest.Application.Features.Parties.IPartyStore, PartyStore>();
            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
            builder.Services.AddScoped<ClickGest.Application.Features.Preferences.IUserAppearanceStore, UserAppearanceStore>();
            builder.Services.AddScoped<ClickGest.Application.Features.Administration.IAdministrationStore, AdministrationStore>();
            builder.Services.AddScoped<ClickGest.Application.Features.Distribution.IReleaseStore, ReleaseStore>();
            builder.Services.AddScoped<ClickGest.Application.Features.Accounts.IAccountRecovery, AccountRecovery>();
            builder.Services.AddScoped<ClickGest.Application.Features.Accounts.IMyAccountStore, MyAccountStore>();
            builder.Services.AddScoped<ClickGest.Application.Features.Accounts.IProgressiveRegistration, ProgressiveRegistration>();
            builder.Services.AddSingleton<ClickGest.Application.Features.Accounts.IAccountTokenDelivery, SmtpAccountTokenDelivery>();
            builder.Services.AddSingleton<ClickGest.Application.Features.Operations.IInventoryAlertMail,SmtpInventoryAlertMail>();

            // Authentication primitives. The signing key is never versioned: it comes
            // from User Secrets or an environment variable. ValidateOnStart fails fast
            // when it is missing or weaker than 32 bytes.
            builder.Services
                .AddOptions<JwtOptions>()
                .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
                .Validate(
                    options => options.IsValid(out _),
                    "La configuracion Authentication:Jwt no es valida. Revisa Issuer, Audience, SigningKey (>= 32 bytes) y tiempos.")
                .ValidateOnStart();

            builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
            builder.Services.AddSingleton<ITokenService, JwtTokenService>();

            return builder;
        }
    }
}
