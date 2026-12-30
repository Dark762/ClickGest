using Microsoft.AspNetCore.Components.Authorization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.JSInterop;

namespace App.Shared.Services;

public sealed record InvitationProblem(string? Code)
{
    public string RecipientMessage => Code switch
    {
        "invitation_capacity_reached" => "La invitación está vigente, pero la empresa ha alcanzado su límite de usuarios. Contacta con el administrador de tu empresa; podrás volver a intentarlo con este enlace mientras siga vigente.",
        "invitation_subscription_unavailable" => "La invitación está vigente, pero la suscripción de la empresa no permite incorporaciones. Contacta con su administrador y vuelve a intentarlo.",
        _ => "La empresa no puede aceptar nuevas incorporaciones en este momento. Contacta con su administrador."
    };
    public string SenderMessage => Code switch
    {
        "invitation_already_member" => "Este usuario ya pertenece a tu empresa. Puedes cambiar su rol desde la pestaña Usuarios.",
        "invitation_already_pending" => "Este correo ya tiene una invitación pendiente en tu empresa. Espera a que la acepte o cancela la invitación anterior para enviar una nueva.",
        "invitation_capacity_reached" => "No hay plazas disponibles en tu plan. Las personas del equipo y las invitaciones pendientes ocupan plazas. Cancela una invitación pendiente, libera una plaza o solicita un cambio de plan.",
        "invitation_subscription_unavailable" => "No se puede enviar la invitación porque la suscripción no está activa. Contacta con el administrador de la plataforma.",
        _ => "No se puede enviar la invitación en este momento."
    };
}
public sealed class InvitationBlockedException(string message) : Exception(message) { }
public sealed record InvitationPreview(string Email, string CompanyName, string RoleName, bool RequiresNewAccount, bool RequiresName);
public sealed record PublicSubscriptionPlan(string Id, string Name, int? MaxUsers, int? MaxTenants, int? MaxProducts, decimal MonthlyPrice);
public sealed record AuthUser(Guid Id, string Email, string FullName);
public sealed record AuthTenant(Guid Id, string CommercialName, Guid RoleId, string RoleName, string[] Permissions);
public sealed record AuthTenantOption(Guid Id, string CommercialName, Guid RoleId, string RoleName);
public sealed record AuthReply(bool RequiresTenantSelection, string? AccessToken, DateTimeOffset? AccessTokenExpiresAt,
    string? RefreshToken, DateTimeOffset? RefreshTokenExpiresAt, AuthUser User, AuthTenant? Tenant, AuthTenantOption[] AvailableTenants, bool RequiresOnboarding = false, string? OnboardingToken = null, bool IsPlatformSession = false, bool CanManageSubscription = false, bool IsBillingOnly = false);

public interface ISessionStore
{
    Task<string?> ReadAsync();
    Task WriteAsync(string? refreshToken);
}
// Web credentials are held by the server-side session registry, not browser storage.
public sealed class VolatileSessionStore : ISessionStore
{
    public Task<string?> ReadAsync() => Task.FromResult<string?>(null);
    public Task WriteAsync(string? refreshToken) => Task.CompletedTask;
}
// The same snapshot and lock are shared by all web circuits of one browser session.
public sealed class AuthSessionSnapshot
{
    public SemaphoreSlim Gate { get; } = new(1, 1);
    public AuthReply? Current { get; set; }
    public string? WebSessionId { get; set; }
    public DateTimeOffset? WebExpiresAt { get; set; }
}
public interface IWebSessionBinding
{
    Task<AuthSessionSnapshot?> RestoreAsync(Task<AuthenticationState>? hostState);
    Task EstablishAsync(AuthSessionSnapshot state);
    void Invalidate(AuthSessionSnapshot state);
}
public sealed class AuthSession(HttpClient http, ISessionStore store, IWebSessionBinding? web = null, AppearancePlatform? platform = null, IJSRuntime? js = null, INativeCatalogCache? nativeCatalogCache = null)
    : AuthenticationStateProvider, IHostEnvironmentAuthenticationStateProvider
{
    private sealed record LoginPayload(string Email, string Password, Guid? TenantId, bool CompanyAccess, string? ClientPlatform, string? ClientOs, string? ClientBrowser);
    private sealed record ClientDevice(string? Os, string? Browser);
    private sealed record InvitePayload(string Token, string Password, string? FullName);
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));
    private AuthSessionSnapshot state = new();
    private AuthReply? current { get => state.Current; set => state.Current = value; }
    private Task<AuthenticationState>? hostState;
    private readonly SemaphoreSlim bindGate = new(1, 1);
    private bool bound;
    public void SetAuthenticationState(Task<AuthenticationState> authenticationState) => hostState = authenticationState;
    private async Task<SemaphoreSlim> LockSessionAsync()
    {
        if (web is not null && !bound)
        {
            await bindGate.WaitAsync();
            try
            {
                if (!bound)
                {
                    state = await web.RestoreAsync(hostState) ?? state;
                    bound = true;
                }
            }
            finally { bindGate.Release(); }
        }
        while (true)
        {
            var snapshot = state;
            await snapshot.Gate.WaitAsync();
            if (ReferenceEquals(snapshot, state)) return snapshot.Gate;
            snapshot.Gate.Release();
        }
    }
    private string? onboardingToken;
    public bool HasOnboarding => !string.IsNullOrEmpty(onboardingToken);
    private bool initialized;
    public bool IsWebHost => web is not null;
    public INativeCatalogCache? CatalogCache => web is null ? nativeCatalogCache : null;
    public bool IsPlatformSession => current?.IsPlatformSession == true;
    public bool CanManageSubscription => current?.CanManageSubscription == true;
    public bool IsBillingOnly => current?.IsBillingOnly == true;
    private sealed record AuthMe(Guid UserId,string Email,string FullName,Guid? TenantId,string? TenantName,Guid? RoleId,string? RoleName,string[] Permissions,bool IsPlatformSession,bool CanManageSubscription,bool IsBillingOnly);
    public AuthTenant? Tenant => current?.Tenant;
    public AuthUser? User => current?.User;
    // Native read lease lives only in memory. It never authorizes server operations
    // or restores an offline identity after restart.
    public DateTimeOffset? NativeCatalogReadUntil(Guid userId,Guid tenantId)
    {
        var reply=current;
        var now=DateTimeOffset.UtcNow;
        if(web is not null || platform?.Name is not ("mobile" or "desktop") || !initialized ||
            reply is null || reply.IsPlatformSession || reply.IsBillingOnly || reply.User.Id!=userId ||
            reply.Tenant?.Id!=tenantId || !reply.Tenant.Permissions.Contains("catalog.read",StringComparer.Ordinal) ||
            reply.AccessTokenExpiresAt is not { } expiration || expiration<=now)
            return null;
        return expiration<now.AddMinutes(5)?expiration:now.AddMinutes(5);
    }
    // Web's local view is scoped to the currently open document, never stored.
    public DateTimeOffset? WebCatalogReadUntil(Guid userId,Guid tenantId)
    {
        var reply=current;var now=DateTimeOffset.UtcNow;
        if(web is null || !initialized || reply is null || reply.IsPlatformSession || reply.IsBillingOnly ||
            reply.User.Id!=userId || reply.Tenant?.Id!=tenantId || !reply.Tenant.Permissions.Contains("catalog.read",StringComparer.Ordinal) ||
            reply.AccessTokenExpiresAt is not { } expiration || state.WebExpiresAt is not { } sessionExpiration)
            return null;
        var until=new[]{expiration,sessionExpiration,now.AddMinutes(5)}.Min();
        return until>now?until:null;
    }
    public bool Has(string permission) => !IsBillingOnly && current?.Tenant?.Permissions.Contains(permission, StringComparer.Ordinal) == true;
    private AuthenticationState State()
    {
        if (!initialized || current is null || (!current.IsPlatformSession && current.Tenant is null)) return Anonymous;
        var claims = new List<Claim> { new(ClaimTypes.Name, current.User.FullName), new(ClaimTypes.NameIdentifier, current.User.Id.ToString()) };
        if (current.IsPlatformSession) claims.Add(new Claim("session_scope", "platform"));
        else if (current.Tenant is { } tenant)
        {
            if (!IsBillingOnly) claims.Add(new Claim(ClaimTypes.Role, tenant.RoleName));
            if (!IsBillingOnly) claims.AddRange(tenant.Permissions.Select(p => new Claim("permission", p)));
        }
        return new(new ClaimsPrincipal(new ClaimsIdentity(claims, "ClickGest", ClaimTypes.Name, ClaimTypes.Role)));
    }
    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var gate = await LockSessionAsync();
        try { await RestoreLocked(); return State(); } finally { gate.Release(); }
    }
    private async Task RestoreLocked()
    {
        if (web is not null && state.WebExpiresAt <= DateTimeOffset.UtcNow)
        {
            await ClearLocked();
            return;
        }
        if (initialized) return;
        initialized = true;
        try
        {
            if (web is not null)
            {
                if (current is null) return;
                if (current.AccessTokenExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(40) && current.RefreshToken is { } refresh)
                    await RefreshLocked(refresh);
                else
                {
                    await ReadAccessLocked(false);
                }
            }
            else
            {
                var refresh = await store.ReadAsync();
                if (!string.IsNullOrEmpty(refresh)) await RefreshLocked(refresh);
            }
        }
        catch (HttpRequestException) { initialized = false; } // Network failure is not revocation.
        catch (OperationCanceledException) { initialized = false; }
        catch { await ClearLocked(); }
    }
    // Refresh permissions from the authoritative API without changing company or session scope.
    private async Task<bool> ReadAccessLocked(bool notify)
    {
        var prior = current;
        if (prior?.AccessToken is not { } access) return false;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var response = await http.SendAsync(request);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        { await ClearLocked(); return false; }
        response.EnsureSuccessStatusCode();
        var me = await response.Content.ReadFromJsonAsync<AuthMe>() ?? throw new InvalidOperationException();
        if (me.UserId != prior.User.Id || me.TenantId != prior.Tenant?.Id || me.IsPlatformSession != prior.IsPlatformSession ||
            (me.TenantId.HasValue && (!me.RoleId.HasValue || me.Permissions is null)))
            throw new InvalidOperationException("La identidad de la sesión cambió.");
        var updated = prior with { User = new(me.UserId, me.Email, me.FullName),
            Tenant = me.TenantId is { } id && me.RoleId is { } role ? new(id, me.TenantName ?? "", role, me.RoleName ?? "", me.Permissions) : null,
            CanManageSubscription = me.CanManageSubscription, IsBillingOnly = me.IsBillingOnly };
        bool changed = prior.User != updated.User || prior.CanManageSubscription != updated.CanManageSubscription ||
            prior.IsBillingOnly != updated.IsBillingOnly || prior.Tenant?.RoleId != updated.Tenant?.RoleId ||
            prior.Tenant?.RoleName != updated.Tenant?.RoleName || prior.Tenant?.CommercialName != updated.Tenant?.CommercialName ||
            !(prior.Tenant?.Permissions ?? []).SequenceEqual(updated.Tenant?.Permissions ?? []);
        if (changed) CatalogCache?.Clear();
        current = updated;
        if (notify && changed) NotifyAuthenticationStateChanged(Task.FromResult(State()));
        return true;
    }

    public async Task<bool> RefreshAccessAsync()
    {
        var gate = await LockSessionAsync();
        try
        {
            await RestoreLocked();
            if (!initialized || current is null) return false;
            if (current.AccessTokenExpiresAt <= DateTimeOffset.UtcNow.AddSeconds(40) && current.RefreshToken is { } refresh)
                if (!await RefreshLocked(refresh)) return false;
            return await ReadAccessLocked(true);
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) { return false; }
        catch { await ClearLocked(); return false; }
        finally { gate.Release(); }
    }

    private async Task SetLocked(AuthReply reply, bool notify = true)
    {
        if ((reply.IsPlatformSession == (reply.Tenant is not null)) || string.IsNullOrEmpty(reply.AccessToken) || string.IsNullOrEmpty(reply.RefreshToken)) throw new InvalidOperationException("Sesión no válida.");
        await store.WriteAsync(reply.RefreshToken);
        CatalogCache?.Clear();
        onboardingToken = null; current = reply; initialized = true;
        if (notify) NotifyAuthenticationStateChanged(Task.FromResult(State()));
    }
    private async Task ClearLocked()
    {
        web?.Invalidate(state);
        CatalogCache?.Clear();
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
    public async Task<AuthReply> LoginAsync(string email, string password, Guid? tenantId, bool companyAccess = false)
    {
        var gate = await LockSessionAsync();
        try
        {
            ClientDevice? device = null;
            if (platform?.Name == "web" && js is not null)
            {
                try { device = await js.InvokeAsync<ClientDevice>("clickgestAppearance.device"); }
                catch (JSException) { }
                catch (InvalidOperationException) { }
                catch (OperationCanceledException) { }
            }
            using var response = await http.PostAsJsonAsync("api/auth/login", new LoginPayload(email, password, tenantId, companyAccess,
                platform?.Name, device?.Os ?? platform?.OperatingSystem, device?.Browser));
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException("No se pudo iniciar sesión. Comprueba tus datos y el acceso a la empresa.");
            var reply = await response.Content.ReadFromJsonAsync<AuthReply>() ?? throw new InvalidOperationException("Respuesta no válida.");
            if (reply.RequiresOnboarding)
            {
                if (string.IsNullOrEmpty(reply.OnboardingToken)) throw new InvalidOperationException("Sesión limitada no válida.");
                web?.Invalidate(state);
                CatalogCache?.Clear();
                await store.WriteAsync(null); current = null; onboardingToken = reply.OnboardingToken; initialized = true;
                NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
            }
            else if (!reply.RequiresTenantSelection)
            {
                if (web is null) await SetLocked(reply);
                else
                {
                    // A fresh login must use a different handle, even for the same user.
                    web.Invalidate(state);
                    current = null;
                    var replacement = new AuthSessionSnapshot();
                    await replacement.Gate.WaitAsync();
                    try
                    {
                        state = replacement;
                        await SetLocked(reply, notify: false);
                        await web.EstablishAsync(state);
                        NotifyAuthenticationStateChanged(Task.FromResult(State()));
                    }
                    catch
                    {
                        await ClearLocked();
                        throw;
                    }
                    finally { replacement.Gate.Release(); }
                }
            }
            return reply;
        }
        finally { gate.Release(); }
    }
    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, Guid? expectedUserId = null, Guid? expectedTenantId = null, bool? expectedPlatformSession = null)
    {
        var gate = await LockSessionAsync();
        try
        {
            await RestoreLocked();
            if (web is not null && !initialized) throw new HttpRequestException("No se pudo restaurar la sesión.");
            if ((expectedUserId.HasValue && current?.User.Id != expectedUserId) ||
                (expectedTenantId.HasValue && current?.Tenant?.Id != expectedTenantId) ||
                (expectedPlatformSession.HasValue && current?.IsPlatformSession != expectedPlatformSession))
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
    public async Task<bool> CheckPlatformAccessAsync(Guid userId)
    {
        if (User?.Id != userId || !IsPlatformSession || Tenant is not null) return false;
        try
        {
            using var response = await SendAsync(HttpMethod.Get, "api/platform/access",
                expectedUserId: userId, expectedPlatformSession: true);
            return response.StatusCode == HttpStatusCode.NoContent
                && User?.Id == userId && IsPlatformSession && Tenant is null;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    // Anonymous read: never sends an access token or depends on a tenant session.
    public async Task<bool> IsServerReachableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using var response = await http.GetAsync("api/public/connectivity", timeout.Token);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) { return false; }
    }
    public async Task<PublicSubscriptionPlan[]> GetPublicPlansAsync(CancellationToken cancellationToken = default)
    {
        return await http.GetFromJsonAsync<PublicSubscriptionPlan[]>("api/public/plans", cancellationToken)
            ?? throw new InvalidOperationException("No se pudo leer el catálogo de planes.");
    }

    public async Task<T> GetAsync<T>(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>() ?? throw new InvalidOperationException("Respuesta vacía.");
    }
    private static async Task ThrowIfInvitationBlockedAsync(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.Conflict) return;
        var problem = await response.Content.ReadFromJsonAsync<InvitationProblem>() ?? new InvitationProblem(null);
        throw new InvitationBlockedException(problem.RecipientMessage);
    }

    public async Task<InvitationPreview?> PreviewInvitationAsync(string token)
    {
        using var response = await http.PostAsJsonAsync("api/tenant/admin/invitations/preview", new { Token = token });
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await ThrowIfInvitationBlockedAsync(response);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<InvitationPreview>() ?? throw new InvalidOperationException("Respuesta vacía.");
    }
    public async Task AcceptInvitationWithSessionAsync(string token, string? fullName, Guid expectedUserId)
    {
        using var response = await SendAsync(HttpMethod.Post, "api/tenant/admin/invitations/accept-session",
            new { Token = token, FullName = fullName }, expectedUserId: expectedUserId);
        await ThrowIfInvitationBlockedAsync(response);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Invitación o sesión no válida.");
    }
    public async Task AcceptInvitationAsync(string token, string password, string? fullName)
    {
        using var response = await http.PostAsJsonAsync("api/tenant/admin/invitations/accept", new InvitePayload(token, password, fullName));
        await ThrowIfInvitationBlockedAsync(response);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Invitación inválida o caducada.");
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
        var gate = await LockSessionAsync();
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
    public async Task ForgetRevokedSessionAsync()
    {
        var gate = await LockSessionAsync();
        try { await ClearLocked(); } finally { gate.Release(); }
    }
    public async Task UpdateDisplayNameAsync(string name, Guid userId)
    {
        using var response = await SendAsync(HttpMethod.Put, "api/me/profile", new { FullName=name }, expectedUserId:userId);
        response.EnsureSuccessStatusCode();
        var gate = await LockSessionAsync();
        try
        {
            if (current?.User.Id == userId)
            {
                current = current with { User=current.User with { FullName=name } };
                NotifyAuthenticationStateChanged(Task.FromResult(State()));
            }
        }
        finally { gate.Release(); }
    }
    public async Task LogoutAsync()
    {
        var gate = await LockSessionAsync();
        try
        {
            if (web is not null) await RestoreLocked();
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
