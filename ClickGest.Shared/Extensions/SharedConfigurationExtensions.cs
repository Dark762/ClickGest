using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using System.IO;

namespace ClickGest.Shared.Extensions
{
    public static class SharedConfigurationExtensions
    {
        public static TBuilder AddSharedSettings<TBuilder>(this TBuilder builder) where TBuilder : IHostApplicationBuilder
        {
            
            var basePath = AppContext.BaseDirectory;
            var sharedSettingsPath = Path.Combine(basePath, "appsettings.global.json");

            if (File.Exists(sharedSettingsPath))
            {
                builder.Configuration.AddJsonFile(sharedSettingsPath, optional: true, reloadOnChange: true);
            }

            return builder;
        }
    }
}
