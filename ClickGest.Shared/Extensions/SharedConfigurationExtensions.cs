using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Hosting;

namespace ClickGest.Shared.Extensions;

public static class SharedConfigurationExtensions
{
    private static readonly string[] ServerAreas = ["API", "Web", "AppHost", "Watchdog"];

    public static TBuilder AddSharedSettings<TBuilder>(this TBuilder builder, string area)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Configuration.AddSharedSettings(builder.Environment, area);
        return builder;
    }

    public static void AddSharedSettings(this IConfigurationManager configuration, IHostEnvironment environment, string area)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var root = Path.Combine(AppContext.BaseDirectory, "Configuration");

        // During local development read the central checkout directly, including untracked
        // private files. Published services fall back to their own output directory.
        if (environment.IsDevelopment())
        {
            for (var directory = new DirectoryInfo(environment.ContentRootPath);
                 directory is not null; directory = directory.Parent)
            {
                var shared = Path.Combine(directory.FullName, "ClickGest.Shared");
                if (File.Exists(Path.Combine(shared, "ClickGest.Shared.csproj")) &&
                    Directory.Exists(Path.Combine(shared, "Configuration")))
                {
                    root = Path.Combine(shared, "Configuration");
                    break;
                }
            }
        }

        var privateRootSetting = configuration["ClickGest:Configuration:PrivateRoot"];
        var privateRoot = string.IsNullOrWhiteSpace(privateRootSetting)
            ? root
            : Path.GetFullPath(privateRootSetting, environment.ContentRootPath);

        configuration.AddSharedSettings(area, environment.EnvironmentName, root, privateRoot);
    }

    // Explicit roots also permit deterministic tests without depending on the current directory.
    public static void AddSharedSettings(this IConfigurationManager configuration, string area,
        string environmentName, string root, string privateRoot)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (!ServerAreas.Contains(area, StringComparer.Ordinal))
            throw new ArgumentException("Area de configuracion no permitida.", nameof(area));
        if (string.IsNullOrWhiteSpace(environmentName) ||
            !environmentName.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new ArgumentException("Nombre de entorno no permitido.", nameof(environmentName));

        var sources = configuration.Sources;
        var environmentFile = $"appsettings.{environmentName}.json";
        // Insert defaults before the original appsettings, leaving the original User Secrets,
        // environment variables and command-line providers at their original higher priority.
        var firstDefault = -1;
        var lastDefault = -1;
        for (var i = 0; i < sources.Count; i++)
        {
            if (sources[i] is not JsonConfigurationSource json)
                continue;
            var name = Path.GetFileName(json.Path);
            if (!string.Equals(name, "appsettings.json", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(name, environmentFile, StringComparison.OrdinalIgnoreCase))
                continue;
            if (firstDefault < 0) firstDefault = i;
            lastDefault = i;
        }

        var position = firstDefault < 0 ? 0 : firstDefault;
        void Insert(string path, bool optional, bool reload, int index)
        {
            var source = new JsonConfigurationSource
            {
                Path = Path.GetFullPath(path),
                Optional = optional,
                ReloadOnChange = reload
            };
            source.ResolveFileProvider();
            sources.Insert(index, source);
        }

        Insert(Path.Combine(root, "Global", "appsettings.json"), false, true, position++);
        Insert(Path.Combine(root, "Global", environmentFile), true, true, position++);
        Insert(Path.Combine(root, area, "appsettings.json"), false, true, position++);
        Insert(Path.Combine(root, area, environmentFile), true, true, position++);

        // Private files have priority over JSON defaults but not over User Secrets/env/CLI.
        // No global private file: each service receives only its own credentials.
        var privatePosition = lastDefault < 0 ? position : lastDefault + 5;
        Insert(Path.Combine(privateRoot, area, "appsettings.Private.json"), true, false, privatePosition++);
        Insert(Path.Combine(privateRoot, area, $"appsettings.{environmentName}.Private.json"), true, false, privatePosition);
    }
}
