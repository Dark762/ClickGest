// Linked into App.Shared to keep client and server comparison identical.
#if CLICKGEST_UI
namespace App.Shared.Services;
#else
namespace ClickGest.Shared.Distribution;
#endif

public static class ReleasePolicy
{
    public static bool ValidTarget(string platform, string channel) =>
        (platform is "web" or "windows" or "android") && (channel is "stable" or "qa");

    // MAUI Windows can report a fourth MSIX component (zero) and older builds 1.0.
    public static string? Normalize(string? text)
    {
        if (text is null || text.Length > 24 || !Version.TryParse(text, out var version) ||
            version.Revision > 0 || version.Major > 65535 || version.Minor > 65535 || version.Build > 65535)
            return null;
        return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }

    public static long? Code(string? text)
    {
        var normalized = Normalize(text);
        if (normalized is null) return null;
        var v = Version.Parse(normalized);
        return ((long)v.Major << 32) | ((long)v.Minor << 16) | (uint)v.Build;
    }

    public static string Status(string installed, ReleaseInfo? release)
    {
        var code = Code(installed);
        if (code is null || release is null || Code(release.Version) is null || Code(release.MinimumVersion) is null) return "unknown";
        if (Code(release.MinimumVersion) is { } minimum && code.Value < minimum) return "required";
        return Code(release.Version) is { } latest && code.Value < latest ? "available" : "current";
    }

    public static bool ValidPublication(PublishRelease request)
        => ValidTarget(request.Platform, request.Channel) &&
           Normalize(request.Version) == request.Version && Code(request.Version) is { } version &&
           Normalize(request.MinimumVersion) == request.MinimumVersion && Code(request.MinimumVersion) is { } minimum &&
           minimum <= version && (request.Platform != "web" || minimum == 0) &&
           (request.Channel != "qa" || minimum == 0) &&
           request.Notes is { Length: > 0 and <= 2000 } && !string.IsNullOrWhiteSpace(request.Notes);
}

public sealed record PublishRelease(string Platform, string Channel, string Version, string MinimumVersion, string Notes);
public sealed record ClientVersionReport(string Platform, string Channel, string Version);

// Parameterless DTO: Dapper maps PostgreSQL timestamptz to DateTime.
public sealed class ReleaseInfo
{
    public string Platform { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Version { get; set; } = "";
    public string MinimumVersion { get; set; } = "";
    public string Notes { get; set; } = "";
    public DateTime PublishedAt { get; set; }
}
public sealed class VersionUsage
{
    public string Version { get; set; } = "";
    public int Users { get; set; }
}
public sealed record ReleaseOverview(ReleaseInfo? Latest, ReleaseInfo[] History, int Total, VersionUsage[] Usage);
