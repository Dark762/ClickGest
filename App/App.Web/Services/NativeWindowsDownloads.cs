using App.Shared.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace App.Web.Services;

/// <summary>One fixed download target from trusted server configuration. QA files are never served in production.</summary>
public sealed class NativeWindowsDownloads(IConfiguration configuration, IHostEnvironment environment)
{
    public const string DownloadRoute = "/downloads/windows/package";
    public const string TestFileName = "ClickGest-Test-Windows-x64.zip";
    public sealed record Package(WindowsDownloadInfo Info, string? LocalPath, Uri? ReleaseUri);

    public Package? Resolve()
    {
        if (environment.IsDevelopment())
        {
            var directory = configuration["NativeDownloads:Windows:DevelopmentDirectory"];
            if (!string.IsNullOrWhiteSpace(directory) && Path.IsPathFullyQualified(directory))
            {
                var path = Path.Combine(directory, TestFileName);
                if (File.Exists(path)) return new(new("Pruebas locales", true, null), path, null);
            }
        }

        var version = configuration["NativeDownloads:Windows:Version"]?.Trim();
        var digest = configuration["NativeDownloads:Windows:Sha256"]?.Trim();
        if (string.IsNullOrWhiteSpace(version) || version.Length > 64 ||
            digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit) ||
            !Uri.TryCreate(configuration["NativeDownloads:Windows:ReleaseUrl"], UriKind.Absolute, out var url) ||
            url.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(url.Host) || url.IsLoopback ||
            !string.IsNullOrEmpty(url.UserInfo) || !string.IsNullOrEmpty(url.Query) || !string.IsNullOrEmpty(url.Fragment) ||
            !new[] { ".msix", ".msixbundle", ".zip", ".appinstaller" }.Contains(Path.GetExtension(url.AbsolutePath), StringComparer.OrdinalIgnoreCase))
            return null;
        return new(new(version, false, digest.ToUpperInvariant()), null, url);
    }
}
