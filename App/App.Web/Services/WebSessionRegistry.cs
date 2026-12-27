using App.Shared.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.JSInterop;
using System.Security.Claims;
using System.Security.Cryptography;

namespace App.Web.Services;

public sealed record WebSessionGrant(string Grant);

public sealed class WebSessionRegistry : IDisposable
{
    public const string SessionClaim = "clickgest:web-session";
    public sealed record Entry(string Id, Guid UserId, DateTimeOffset ExpiresAt, AuthSessionSnapshot State);
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 20000 });
    private readonly object sync = new();

    private static string RandomId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public string CreateGrant(AuthSessionSnapshot state)
    {
        var reply = state.Current ?? throw new InvalidOperationException("Sesión no válida.");
        if (reply.RefreshTokenExpiresAt is not { } expires || expires <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException("Sesión caducada.");
        var id = RandomId();
        var grant = RandomId();
        state.WebSessionId = id;
        state.WebExpiresAt = expires;
        var entry = new Entry(id, reply.User.Id, expires, state);
        cache.Set("s:" + id, entry, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpiration = expires });
        cache.Set("g:" + grant, id, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60) });
        return grant;
    }

    private Entry? Find(string? id)
    {
        if (string.IsNullOrEmpty(id) || !cache.TryGetValue<Entry>("s:" + id, out var entry) || entry is null)
            return null;
        return entry.State.Current?.User.Id == entry.UserId ? entry : null;
    }

    public Entry? Resolve(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true) return null;
        var entry = Find(principal.FindFirst(SessionClaim)?.Value);
        return entry is not null && principal.FindFirst(ClaimTypes.NameIdentifier)?.Value == entry.UserId.ToString()
            ? entry : null;
    }

    public Entry? ConsumeGrant(string? grant)
    {
        if (string.IsNullOrEmpty(grant) || grant.Length != 64) return null;
        lock (sync)
        {
            if (!cache.TryGetValue<string>("g:" + grant, out var id)) return null;
            cache.Remove("g:" + grant);
            return Find(id);
        }
    }

    public void Invalidate(AuthSessionSnapshot state)
    {
        if (state.WebSessionId is { } id) cache.Remove("s:" + id);
        // Keep the original expiry so an already-open circuit cannot revive it.
    }

    public void Dispose() => cache.Dispose();
}

public sealed class WebSessionBinding(WebSessionRegistry registry, IJSRuntime js) : IWebSessionBinding
{
    public async Task<AuthSessionSnapshot?> RestoreAsync(Task<AuthenticationState>? hostState) =>
        hostState is null ? null : registry.Resolve((await hostState).User)?.State;

    public async Task EstablishAsync(AuthSessionSnapshot state)
    {
        var grant = registry.CreateGrant(state);
        try
        {
            if (!await js.InvokeAsync<bool>("clickgestSession.establish", grant))
                throw new InvalidOperationException("No se pudo conservar la sesión del navegador.");
        }
        catch
        {
            registry.Invalidate(state);
            throw;
        }
    }

    public void Invalidate(AuthSessionSnapshot state) => registry.Invalidate(state);
}
