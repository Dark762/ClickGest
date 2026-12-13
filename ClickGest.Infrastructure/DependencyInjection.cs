using ClickGest.Domain.Interfaces;
using ClickGest.Infrastructure.Persistence;
using ClickGest.Infrastructure.Persistence.Context;
using ClickGest.Infrastructure.Persistence.Dapper;
using ClickGest.Shared.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;


namespace ClickGest.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddNpgsqlDataSource("clickgest");

            services.AddSingleton<IDbConnectionFactory>(sp =>
            {
                var dataSource = sp.GetRequiredService<NpgsqlDataSource>();
                return new NpgsqlConnectionFactory(dataSource);
            });
            services.AddScoped<ICustomerRepository, CustomerRepository>();
            services.AddScoped<ITenantRepository, TenantRepository>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<ITenantUserRepository, TenantUserRepository>();
            services.AddScoped<IRoleRepository, RoleRepository>();
            services.AddScoped<IAuditLogRepository, AuditLogRepository>();

            services.AddScoped<IUnitOfWork, UnitOfWork>();

            return services;
        }
    }
}
