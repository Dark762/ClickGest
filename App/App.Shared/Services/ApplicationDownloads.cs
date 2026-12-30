namespace App.Shared.Services;

public sealed record WindowsDownloadInfo(string Version, bool IsTest, string? Sha256);

/// <summary>Includes only published metadata, never file paths or private storage credentials.</summary>
public sealed class ApplicationDownloads(Func<WindowsDownloadInfo?>? getWindows = null)
{
    public WindowsDownloadInfo? Windows => getWindows?.Invoke();
}
