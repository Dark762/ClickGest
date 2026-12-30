using global::App.Shared.Services;
using Microsoft.Maui.Storage;

namespace ClickGest.App.Native;

/// <summary>Never store the refresh credential in preferences or plaintext files.</summary>
public sealed class MauiSessionStore : ISessionStore
{
    private const string Key = "clickgest.auth.refresh";
    public Task<string?> ReadAsync() => SecureStorage.Default.GetAsync(Key);
    public async Task WriteAsync(string? refreshToken)
    {
        if (refreshToken is null) SecureStorage.Default.Remove(Key);
        else await SecureStorage.Default.SetAsync(Key, refreshToken);
    }
}
