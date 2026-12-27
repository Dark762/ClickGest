using ClickGest.Application.Common;
using ClickGest.Application.Features.Administration;
using ClickGest.Domain.Interfaces;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ClickGest.API.Authentication
{
    /// <summary>
    /// Validates the access token session and resolves the active tenant from the
    /// server-side membership on every authenticated request. A revoked session or
    /// membership therefore loses access immediately, even if the JWT has not expired.
    /// </summary>
    public sealed class TenantContextMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<TenantContextMiddleware> _logger;

        public TenantContextMiddleware(
            RequestDelegate next,
            ILogger<TenantContextMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(
            HttpContext context,
            TenantContext tenantContext,
            IUserSessionRepository sessions,
            ITenantUserRepository memberships,
            IRoleRepository roles, IUserRepository users, IConfiguration configuration, IAdministrationStore administration)
        {
            if (context.User.Identity?.IsAuthenticated != true)
            {
                await _next(context);
                return;
            }

            string? sub = context.User.FindFirstValue("sub");
            string? tenantIdClaim = context.User.FindFirstValue("tenant_id");
            string? sessionIdClaim = context.User.FindFirstValue("jti");
            string? email = context.User.FindFirstValue("email");
            var scope = context.User.FindFirstValue("session_scope");
            bool platform = scope == "platform";

            if (!Guid.TryParse(sub, out Guid userId) ||
                (platform ? tenantIdClaim is not null : scope is not null || !Guid.TryParse(tenantIdClaim, out _)) ||
                !Guid.TryParse(sessionIdClaim, out Guid sessionId))
            {
                await RejectAsync(context, StatusCodes.Status401Unauthorized,
                    "Sesion no valida", "El token no contiene la identidad o la empresa esperada.");
                return;
            }

            Guid? boundTenant = platform ? null : Guid.Parse(tenantIdClaim!);
            var session = await sessions.GetActiveByIdAsync(sessionId, userId);
            if (session is null || session.TenantId != boundTenant)
            {
                _logger.LogInformation(
                    "Sesion revocada o inexistente. UserId: {UserId}, SessionId: {SessionId}",
                    userId,
                    sessionId);

                await RejectAsync(context, StatusCodes.Status401Unauthorized,
                    "Sesion revocada", "La sesion ha caducado o fue revocada.");
                return;
            }

            if (platform || configuration.GetValue<bool>("Authentication:RequireVerifiedEmail"))
            {
                var account = await users.GetCredentialsByIdAsync(userId);
                if (account is null || !account.EmailVerified)
                {
                    await RejectAsync(context, StatusCodes.Status403Forbidden, "Correo no verificado", "Verifica el correo para continuar.");
                    return;
                }
            }
            if (platform)
            {
                if (!await administration.IsPlatformAdminAsync(userId))
                {
                    // Revocation is permanent for this session, even if the user is provisioned again later.
                    await sessions.TryRevokeAsync(sessionId, userId, DateTimeOffset.UtcNow);
                    await RejectAsync(context, StatusCodes.Status401Unauthorized, "Acceso revocado", "La sesión de plataforma ya no está autorizada.");
                    return;
                }
                tenantContext.ResolvePlatform(userId, sessionId, email ?? string.Empty);
                await _next(context);
                return;
            }

            var tenantId = boundTenant!.Value;
            var membership = await memberships.GetMembershipAsync(userId, tenantId);
            if (membership is null)
            {
                _logger.LogWarning(
                    "Membresia inexistente. UserId: {UserId}, TenantId: {TenantId}",
                    userId,
                    tenantId);

                await RejectAsync(context, StatusCodes.Status403Forbidden,
                    "Acceso revocado", "El usuario ya no pertenece a la empresa activa.");
                return;
            }

            if (!membership.IsTenantActive)
            {
                if (await administration.IsBillingHolderAsync(tenantId,userId,restricted:true))
                {
                    // Explicit allowlist: restricted sessions must never reach ERP endpoints.
                    var path=context.Request.Path;
                    if ((string.Equals(path.Value,"/api/tenant/subscription",StringComparison.OrdinalIgnoreCase) && HttpMethods.IsGet(context.Request.Method)) ||
                        (string.Equals(path.Value,"/api/tenant/subscription/requests",StringComparison.OrdinalIgnoreCase) && HttpMethods.IsPost(context.Request.Method)) ||
                        (string.Equals(path.Value,"/api/auth/me",StringComparison.OrdinalIgnoreCase) && HttpMethods.IsGet(context.Request.Method)) ||
                        (string.Equals(path.Value,"/api/auth/logout",StringComparison.OrdinalIgnoreCase) && HttpMethods.IsPost(context.Request.Method)) ||
                        (path.StartsWithSegments("/api/me/appearance") && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsPut(context.Request.Method))))
                    {
                        tenantContext.ResolveBilling(userId,tenantId,sessionId,email??string.Empty);
                        await _next(context);return;
                    }
                }
                await RejectAsync(context, StatusCodes.Status403Forbidden,
                    "Empresa inactiva", "La empresa activa no esta operativa.");
                return;
            }

            if (membership.RoleId is null || !membership.IsRoleActive)
            {
                await RejectAsync(context, StatusCodes.Status403Forbidden,
                    "Rol inactivo", "El rol asignado no esta activo.");
                return;
            }

            IReadOnlyList<string> permissions =
                await roles.GetPermissionCodesAsync(tenantId, membership.RoleId.Value);

            tenantContext.Resolve(
                userId,
                tenantId,
                sessionId,
                membership.RoleId.Value,
                membership.RoleName ?? string.Empty,
                email ?? string.Empty,
                permissions);

            await _next(context);
        }

        private static async Task RejectAsync(
            HttpContext context,
            int statusCode,
            string title,
            string detail)
        {
            if (statusCode == StatusCodes.Status401Unauthorized)
            {
                context.Response.Headers.WWWAuthenticate = "Bearer";
            }

            var problem = new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = detail,
                Instance = context.Request.Path
            };

            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(problem);
        }
    }
}
