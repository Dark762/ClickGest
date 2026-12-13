using ClickGest.Application.Common;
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
            IRoleRepository roles, IUserRepository users, IConfiguration configuration)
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

            if (!Guid.TryParse(sub, out Guid userId) ||
                !Guid.TryParse(tenantIdClaim, out Guid tenantId) ||
                !Guid.TryParse(sessionIdClaim, out Guid sessionId))
            {
                await RejectAsync(context, StatusCodes.Status401Unauthorized,
                    "Sesion no valida", "El token no contiene la identidad o la empresa esperada.");
                return;
            }

            var session = await sessions.GetActiveByIdAsync(sessionId, userId);
            if (session is null || session.TenantId != tenantId)
            {
                _logger.LogInformation(
                    "Sesion revocada o inexistente. UserId: {UserId}, SessionId: {SessionId}",
                    userId,
                    sessionId);

                await RejectAsync(context, StatusCodes.Status401Unauthorized,
                    "Sesion revocada", "La sesion ha caducado o fue revocada.");
                return;
            }

            if (configuration.GetValue<bool>("Authentication:RequireVerifiedEmail"))
            {
                var account = await users.GetCredentialsByIdAsync(userId);
                if (account is null || !account.EmailVerified)
                {
                    await RejectAsync(context, StatusCodes.Status403Forbidden, "Correo no verificado", "Verifica el correo para continuar.");
                    return;
                }
            }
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
