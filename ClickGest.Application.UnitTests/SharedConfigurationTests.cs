using ClickGest.Shared.Extensions;
using Microsoft.Extensions.Configuration;

namespace ClickGest.Application.UnitTests;

public class SharedConfigurationTests
{
    [Fact]
    public void Loads_area_and_environment_with_private_and_override_precedence()
    {
        var root = Path.Combine(Path.GetTempPath(), "clickgest-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            Write("Global", "appsettings.json", """{"Layer":"global","GlobalOnly":"global","Shared":"base"}""");
            Write("Global", "appsettings.Production.json", """{"Layer":"global-env","Shared":"global-env"}""");
            Write("API", "appsettings.json", """{"Layer":"api","AreaOnly":"api","Shared":"api"}""");
            Write("API", "appsettings.Production.json", """{"Layer":"api-env","Shared":"api-env","EnvOnly":"production"}""");
            Write("API", "appsettings.Development.json", """{"EnvOnly":"development"}""");
            Write("API", "appsettings.Private.json", """{"Layer":"private","PrivateOnly":"local"}""");
            Write("API", "appsettings.Production.Private.json", """{"Layer":"private-env","PrivateOnly":"production"}""");
            Write("Web", "appsettings.Private.json", """{"OtherAreaSecret":"never"}""");
            Write("Global", "appsettings.Private.json", """{"GlobalSecret":"never"}""");
            var original = Path.Combine(root, "appsettings.json");
            File.WriteAllText(original, """{"Layer":"legacy","Legacy":"legacy"}""");

            using var configuration = new ConfigurationManager();
            configuration.AddJsonFile(original);
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Layer"] = "override"
            });
            configuration.AddSharedSettings("API", "Production", root, root);

            Assert.Equal("global", configuration["GlobalOnly"]);
            Assert.Equal("api", configuration["AreaOnly"]);
            Assert.Equal("api-env", configuration["Shared"]);
            Assert.Equal("production", configuration["EnvOnly"]);
            Assert.Equal("production", configuration["PrivateOnly"]);
            Assert.Equal("legacy", configuration["Legacy"]);
            Assert.Equal("override", configuration["Layer"]);
            Assert.Null(configuration["OtherAreaSecret"]);
            Assert.Null(configuration["GlobalSecret"]);
        }
        finally { Directory.Delete(root, recursive: true); }

        void Write(string area, string file, string content)
        {
            var directory = Path.Combine(root, area);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, file), content);
        }
    }

    [Fact]
    public void Mail_settings_inherit_and_allow_secure_provider_override_without_private_template()
    {
        var root = Path.Combine(Path.GetTempPath(), "clickgest-mail-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var area in new[] { "Global", "API", "Web" }) Directory.CreateDirectory(Path.Combine(root, area));
            File.WriteAllText(Path.Combine(root, "Global", "appsettings.json"), "{}");
            File.WriteAllText(Path.Combine(root, "Web", "appsettings.json"), "{}");
            File.WriteAllText(Path.Combine(root, "API", "appsettings.json"), """{"Mail":{"Host":"","Port":587,"From":"","Username":"","Password":""}}""");
            File.WriteAllText(Path.Combine(root, "API", "appsettings.Development.json"), """{"Mail":{"Host":"smtp.example.com","From":"noreply@example.com"}}""");
            using var api = new ConfigurationManager();
            api.AddInMemoryCollection(new Dictionary<string, string?> { ["Mail:Password"] = "fixture" });
            api.AddSharedSettings("API", "Development", root, root);
            Assert.Equal("smtp.example.com", api["Mail:Host"]);
            Assert.Equal("587", api["Mail:Port"]);
            Assert.Equal("fixture", api["Mail:Password"]);
            using var web = new ConfigurationManager();
            web.AddSharedSettings("Web", "Development", root, root);
            Assert.Null(web["Mail:Host"]);
            Assert.Null(web["Mail:Password"]);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Missing_private_files_are_optional_and_invalid_areas_rejected()
    {
        var root = Path.Combine(Path.GetTempPath(), "clickgest-config-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var area in new[] { "Global", "Web" })
            {
                Directory.CreateDirectory(Path.Combine(root, area));
                File.WriteAllText(Path.Combine(root, area, "appsettings.json"), """{"Enabled":true}""");
            }
            using var configuration = new ConfigurationManager();
            configuration.AddSharedSettings("Web", "Development", root, root);
            Assert.Equal("true", configuration["Enabled"], ignoreCase: true);
            Assert.Throws<ArgumentException>(() => configuration.AddSharedSettings("../API", "Development", root, root));
            Assert.Throws<ArgumentException>(() => configuration.AddSharedSettings("Web", "../Production", root, root));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
