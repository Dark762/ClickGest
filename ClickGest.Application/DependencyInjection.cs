using ClickGest.Application.Behaviors;
using ClickGest.Application.Common;
using ClickGest.Application.EventHandlers;
using ClickGest.Shared.Abstractions;
using ClickGest.Shared.Services;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

namespace ClickGest.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplication(this IServiceCollection services) {


            var assembly = Assembly.GetExecutingAssembly();

            services.AddValidatorsFromAssembly(assembly);


            services.AddMediatR(cfg => {
                cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
                cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
            });

            services.AddScoped<INotificationHandler<IAuditableEvent>, AuditHandler>();

            services.AddSingleton<IPasswordHasher, PasswordHasher>();

            return services;
        }
    }
}
