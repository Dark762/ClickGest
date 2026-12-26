using Microsoft.AspNetCore.Components.Authorization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;

namespace App.Shared.Services;

public sealed record AuthUser(Guid Id, string Email, string FullName);
public sealed record AuthTenant(Guid Id, string CommercialName, Guid RoleId, string RoleName, string[] Permissions);
public sealed record AuthTenantOption(Guid Id, string CommercialName, Guid RoleId, string RoleName);
public sealed record AuthReply(bool RequiresTenantSelection, string? AccessToken, DateTimeOffset? AccessTokenExpiresAt,
    string? RefreshToken, DateTimeOffset? RefreshTokenExpiresAt, AuthUser User, AuthTenant? Tenant, AuthTenantOption[] AvailableTenants, bool RequiresOnboarding = false, string? OnboardingToken = null);

public interface ISessionStore
{
    Task<string?> ReadAsync();
    Task WriteAsync(string? refreshToken);
}
// Web: only server-side circuit memory. Full reload requires login; tokens never enter browser storage.
public sealed class VolatileSessionStore : ISessionStore
{
    public Task<string?> ReadAsync() => Task.FromResult<string?>(null);
    public Task WriteAsync(string? refreshToken) => Task.CompletedTask;
}
public sealed class AuthSession(HttpClient http, ISessionStore store) : AuthenticationStateProvider
{
    private sealed record LoginPayload(string Email, string Password, Guid? TenantId);
    private sealed record InvitePayload(string Token, string Password, string? FullName);
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));
    private readonly SemaphoreSlim gate = new(1, 1);
    private AuthReply? current;
    private string? onboardingToken;
    public bool HasOnboarding => !string.IsNullOrEmpty(onboardingToken);
    private bool initialized;
    public AuthTenant? Tenant => current?.Tenant;
    public AuthUser? User => current?.User;
    public bool Has(string permission) => current?.Tenant?.Permissions.Contains(permission, StringComparer.Ordinal) == true;
    private AuthenticationState State()
    {
        if (current?.Tenant is not { } tenant) return Anonymous;
        var claims = new List<Claim> { new(ClaimTypes.Name, current.User.FullName), new(ClaimTypes.NameIdentifier, current.User.Id.ToString()), new(ClaimTypes.Role, tenant.RoleName) };
        claims.AddRange(tenant.Permissions.Select(p => new Claim("permission", p)));
        return new(new ClaimsPrincipal(new ClaimsIdentity(claims, "ClickGest", ClaimTypes.Name, ClaimTypes.Role)));
    }
    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        await gate.WaitAsync();
        try { await RestoreLocked(); return State(); } finally { gate.Release(); }
    }
    private async Task RestoreLocked()
    {
        if (initialized) return;
        initialized = true;
        try { var refresh = await store.ReadAsync(); if (!string.IsNullOrEmpty(refresh)) await RefreshLocked(refresh); }
        catch (HttpRequestException) { initialized = false; } // Network failure is not revocation.
        catch (OperationCanceledException) { initialized = false; }
        catch { await ClearLocked(); }
    }
    private async Task SetLocked(AuthReply reply)
    {
        if (reply.Tenant is null || string.IsNullOrEmpty(reply.AccessToken) || string.IsNullOrEmpty(reply.RefreshToken)) throw new InvalidOperationException("Sesión no válida.");
        await store.WriteAsync(reply.RefreshToken);
        onboardingToken = null; current = reply; initialized = true; NotifyAuthenticationStateChanged(Task.FromResult(State()));
    }
    private async Task ClearLocked()
    {
        onboardingToken = null; current = null; initialized = true;
        try { await store.WriteAsync(null); } finally { NotifyAuthenticationStateChanged(Task.FromResult(Anonymous)); }
    }
    private async Task<bool> RefreshLocked(string refresh)
    {
        using var response = await http.PostAsJsonAsync("api/auth/refresh", new { RefreshToken = refresh });
        if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests) response.EnsureSuccessStatusCode();
        if (!response.IsSuccessStatusCode) { await ClearLocked(); return false; }
        var reply = await response.Content.ReadFromJsonAsync<AuthReply>() ?? throw new InvalidOperationException();
        await SetLocked(reply); return true;
    }
    public async Task<AuthReply> LoginAsync(string email, string password, Guid? tenantId)
    {
        await gate.WaitAsync();
        try
        {
            using var response = await http.PostAsJsonAsync("api/auth/login", new LoginPayload(email, password, tenantId));
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("No se pudo iniciar sesión. Comprueba tus datos y el acceso a la empresa.");
            var reply = await response.Content.ReadFromJsonAsync<AuthReply>() ?? throw new InvalidOperationException("Respuesta no válida.");
            if (reply.RequiresOnboarding)
            {
                if (string.IsNullOrEmpty(reply.OnboardingToken)) throw new InvalidOperationException("Sesión limitada no válida.");
                await store.WriteAsync(null); current = null; onboardingToken = reply.OnboardingToken; initialized = true;
                NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
            }
            else if (!reply.RequiresTenantSelection) await SetLocked(reply);
            return reply;
        }
        finally { gate.Release(); }
    }
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, Guid? expectedUserId = null, Guid? expectedTenantId = null)
    {
        await gate.WaitAsync();
        try
        {
            await RestoreLocked();
            if ((expectedUserId.HasValue && current?.User.Id != expectedUserId) ||
                (expectedTenantId.HasValue && current?.Tenant?.Id != expectedTenantId))
                throw new InvalidOperationException("La identidad de la sesión cambió.");
            if (current?.AccessTokenExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(40) && current?.RefreshToken is { } refresh) await RefreshLocked(refresh);
            if (current?.AccessToken is not { } access) throw new InvalidOperationException("Inicia sesión de nuevo.");
            using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized) await ClearLocked();
            return response;
        }
        finally { gate.Release(); }
    }
    // A tenant role (including Owner) never implies platform access.
    // Do not persist or infer this capability from tenant permissions.
    public async Task<bool> CheckPlatformAccessAsync(Guid userId, Guid tenantId)
    {
        if (User?.Id != userId || Tenant?.Id != tenantId) return false;
        try
        {
            using var response = await SendAsync(HttpMethod.Get, "api/platform/access",
                expectedUserId: userId, expectedTenantId: tenantId);
            return response.StatusCode == HttpStatusCode.NoContent
                && User?.Id == userId && Tenant?.Id == tenantId;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    public async Task<T> GetAsync<T>(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Respuesta vacía.");
    }
    public async Task AcceptInvitationAsync(string token, string password, string? fullName)
    {
        using var response = await http.PostAsJsonAsync("api/tenant/admin/invitations/accept", new InvitePayload(token, password, fullName));
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Invitación inválida, caducada o límite de usuarios alcanzado.");
    }
    private sealed record EmailPayload(string Email);
    private sealed record VerifyPayload(string Token);
    private sealed record ResetPayload(string Token, string NewPassword);
    public async Task RequestCodeAsync(string email, bool verify)
    {
        using var response = await http.PostAsJsonAsync(verify ? "api/account/verification/request" : "api/account/recovery/request", new EmailPayload(email));
        response.EnsureSuccessStatusCode();
    }
    public async Task RedeemCodeAsync(string token, string? newCredential, bool verify)
    {
        using var response = verify
            ? await http.PostAsJsonAsync("api/account/verification/confirm", new VerifyPayload(token))
            : await http.PostAsJsonAsync("api/account/recovery/confirm", new ResetPayload(token, newCredential ?? ""));
        response.EnsureSuccessStatusCode();
    }
    public async Task StartRegistrationAsync(string email, string password)
    {
        using var response = await http.PostAsJsonAsync("api/registration/start", new { Email = email, Password = password });
        response.EnsureSuccessStatusCode();
    }
    public async Task VerifyRegistrationAsync(string email, string password, string token)
    {
        using var response = await http.PostAsJsonAsync("api/registration/verify", new { Email = email, Password = password, Token = token });
        response.EnsureSuccessStatusCode();
    }
    public async Task<HttpResponseMessage> OnboardingAsync(HttpMethod method, string path, object? body = null)
    {
        await gate.WaitAsync();
        try
        {
            if (onboardingToken is not { } token) throw new InvalidOperationException("Inicia sesión para continuar.");
            using var request = new HttpRequestMessage(method, "api/registration/" + path) { Content = body is null ? null : JsonContent.Create(body) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Onboarding", token);
            var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized) await ClearLocked();
            return response;
        }
        finally { gate.Release(); }
    }
    public async Task LogoutAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (onboardingToken is { } limited)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/registration/logout");
                request.Headers.Authorization = new AuthenticationHeaderValue("Onboarding", limited);
                using var response = await http.SendAsync(request);
                response.EnsureSuccessStatusCode();
            }
            else if (current?.AccessToken is { } access)
            {
                if (current.AccessTokenExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(40) && current.RefreshToken is { } refresh)
                    await RefreshLocked(refresh);
                if (current?.AccessToken is { } valid)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/logout");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", valid);
                    using var response = await http.SendAsync(request);
                    if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.Unauthorized)
                        throw new InvalidOperationException("No se pudo revocar la sesión en el servidor.");
                }
            }
        }
        finally { try { await ClearLocked(); } finally { gate.Release(); } }
    }
}
