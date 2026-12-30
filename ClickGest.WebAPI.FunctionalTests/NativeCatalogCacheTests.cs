using ClickGest.App.Native;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class NativeCatalogCacheTests
{
    public sealed record Page(string Name);
    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset wall = DateTimeOffset.UtcNow;
        private long ticks;
        public override DateTimeOffset GetUtcNow() => wall;
        public override long GetTimestamp() => ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public void Advance(TimeSpan by) { wall += by; ticks += by.Ticks; }
        public void RewindWall(TimeSpan by) => wall -= by;
    }
    [Fact]
    public void Ciphertext_is_authenticated_and_bound_to_context()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
        using var cache = new NativeCatalogCache(path);
        var page = new Page("Producto comercial privado");
        Assert.True(cache.Remember("userA/tenantA/filter", page, DateTimeOffset.UtcNow.AddMinutes(2)));
        Assert.DoesNotContain(page.Name, System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path)));
        Assert.Null(cache.Read<Page>("userB/tenantA/filter"));
        Assert.Null(cache.Read<Page>("userA/tenantB/filter"));
        Assert.Null(cache.Read<Page>("userA/tenantA/other"));
        Assert.Equal(page, cache.Read<Page>("userA/tenantA/filter"));
        var bytes = File.ReadAllBytes(path); bytes[^1] ^= 1; File.WriteAllBytes(path, bytes);
        Assert.Null(cache.Read<Page>("userA/tenantA/filter"));
        Assert.False(File.Exists(path));
    }
    [Fact]
    public void Lease_cannot_be_extended_by_wall_clock_or_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
        var clock = new Clock();
        using var cache = new NativeCatalogCache(path, clock);
        Assert.True(cache.Remember("scope", new Page("private"), clock.GetUtcNow().AddHours(1)));
        clock.Advance(TimeSpan.FromMinutes(6)); clock.RewindWall(TimeSpan.FromHours(2));
        Assert.Null(cache.Read<Page>("scope"));
        Assert.False(File.Exists(path));
        Assert.True(cache.Remember("scope", new Page("private"), clock.GetUtcNow().AddSeconds(30)));
        using var restarted = new NativeCatalogCache(path, clock);
        Assert.Null(restarted.Read<Page>("scope"));
        Assert.False(File.Exists(path));
    }
    [Fact]
    public void Explicit_clear_removes_page_and_expiration_is_not_renewed()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".bin");
        var clock = new Clock();
        using var cache = new NativeCatalogCache(path,clock);
        Assert.True(cache.Remember("scope", new Page("private"), clock.GetUtcNow().AddSeconds(20)));
        clock.Advance(TimeSpan.FromSeconds(19));
        Assert.NotNull(cache.Read<Page>("scope"));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(cache.Read<Page>("scope"));
        Assert.True(cache.Remember("scope", new Page("private"), clock.GetUtcNow().AddMinutes(1)));
        cache.Clear();
        Assert.Null(cache.Read<Page>("scope"));
        Assert.False(File.Exists(path));
    }
}
