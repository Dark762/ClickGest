using ClickGest.Application.Behaviors;
using ClickGest.Shared.Common;
using ClickGest.Shared.Services;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace ClickGest.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplication(this IServiceCollection services)
        {


            var assembly = Assembly.GetExecutingAssembly();

            services.AddValidatorsFromAssembly(assembly);


            services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
                cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
            });


            services.AddSingleton<IPasswordHasher, PasswordHasher>();

            return services;
        }
    }
}
