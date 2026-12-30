using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using global::App.Shared.Services;

namespace ClickGest.App.Native;

/// <summary>A bounded encrypted single-page cache. Key and lease are process-only:
/// a restart cannot restore an offline identity or decrypt a previous page.</summary>
public sealed class NativeCatalogCache : INativeCatalogCache, IDisposable
{
    private const int MaxBytes = 256 * 1024;
    private readonly object gate = new();
    private readonly string path;
    private readonly TimeProvider clock;
    private byte[]? key;
    private string? scope;
    private DateTimeOffset until;
    private long started;
    private TimeSpan duration;
    private ITimer? timer;
    private bool disposed;
    public NativeCatalogCache(string path, TimeProvider? clock = null)
    {
        this.path = path;
        this.clock = clock ?? TimeProvider.System;
        Clear();
    }
    public bool Remember<T>(string context, T value, DateTimeOffset expires)
    {
        lock (gate)
        {
            ClearLocked();
            if (disposed) return false;
            var now = clock.GetUtcNow();
            until = expires < now.AddMinutes(5) ? expires : now.AddMinutes(5);
            duration = until - now;
            if (duration <= TimeSpan.Zero) return false;
            byte[]? plain = null;
            var temp = path + ".tmp";
            try
            {
                plain = JsonSerializer.SerializeToUtf8Bytes(value);
                if (plain.Length > MaxBytes) return false;
                key = RandomNumberGenerator.GetBytes(32);
                var blob = new byte[28 + plain.Length];
                RandomNumberGenerator.Fill(blob.AsSpan(0, 12));
                using (var aes = new AesGcm(key, 16))
                    aes.Encrypt(blob.AsSpan(0, 12), plain, blob.AsSpan(28), blob.AsSpan(12, 16), Encoding.UTF8.GetBytes(context));
                File.WriteAllBytes(temp, blob);
                File.Move(temp, path, true);
                scope = context;
                started = clock.GetTimestamp();
                timer = clock.CreateTimer(_ =>
                {
                    lock (gate)
                    {
                        if (key is null) return;
                        var remaining = duration - clock.GetElapsedTime(started);
                        var wall = until - clock.GetUtcNow();
                        if (wall < remaining) remaining = wall;
                        if (remaining <= TimeSpan.Zero) ClearLocked();
                        else timer?.Change(remaining, Timeout.InfiniteTimeSpan);
                    }
                }, null, duration, Timeout.InfiniteTimeSpan);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or NotSupportedException)
            {
                ClearLocked();
                return false;
            }
            finally
            {
                if (plain is not null) CryptographicOperations.ZeroMemory(plain);
                Delete(temp);
            }
        }
    }
    public T? Read<T>(string context) where T : class
    {
        lock (gate)
        {
            if (disposed || key is null) return null;
            if (clock.GetUtcNow() >= until || clock.GetElapsedTime(started) >= duration)
            { ClearLocked(); return null; }
            if (!string.Equals(scope, context, StringComparison.Ordinal)) return null;
            byte[]? plain = null;
            try
            {
                if (new FileInfo(path).Length is < 28 or > MaxBytes + 28)
                    throw new CryptographicException("Invalid cache.");
                var blob = File.ReadAllBytes(path);
                if (blob.Length is < 28 or > MaxBytes + 28) throw new CryptographicException("Invalid cache.");
                plain = new byte[blob.Length - 28];
                using (var aes = new AesGcm(key, 16))
                    aes.Decrypt(blob.AsSpan(0, 12), blob.AsSpan(28), blob.AsSpan(12, 16), plain, Encoding.UTF8.GetBytes(context));
                return JsonSerializer.Deserialize<T>(plain);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or JsonException or NotSupportedException)
            { ClearLocked(); return null; }
            finally { if (plain is not null) CryptographicOperations.ZeroMemory(plain); }
        }
    }
    public void Clear() { lock (gate) ClearLocked(); }
    private void ClearLocked()
    {
        timer?.Dispose(); timer = null;
        if (key is not null) CryptographicOperations.ZeroMemory(key);
        key = null; scope = null;
        Delete(path);
        Delete(path + ".tmp");
    }
    private static void Delete(string file)
    {
        try { File.Delete(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    public void Dispose() { lock (gate) { disposed = true; ClearLocked(); } }
}
