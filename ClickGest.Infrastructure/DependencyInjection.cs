using ClickGest.Domain.Interfaces;
using ClickGest.Infrastructure.Persistence;
using ClickGest.Infrastructure.Persistence.Context;
using ClickGest.Infrastructure.Persistence.Dapper;
using ClickGest.Shared.Abstractions;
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

            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

            return builder;
        }
    }
}
