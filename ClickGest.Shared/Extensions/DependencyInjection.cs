using ClickGest.Shared.Common;
using ClickGest.Shared.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;
using System.Collections.Generic;
using System.Text;

namespace ClickGest.Shared.Extensions
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddSharedServices(this IServiceCollection services)
        {

            services.AddSingleton<IPasswordHasher, PasswordHasher>();

            return services;
        }
    }
}
