using ClickGest.Application.Common;
using ClickGest.Application.Features.Administration;
using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Domain.ReadModels;
using ClickGest.Shared.Results;
using FluentValidation;
using MediatR;
using System.Text.Json;

namespace ClickGest.Application.Features.Auth.Refresh
{
    public sealed record RefreshTokenCommand(string RefreshToken) : IRequest<Result<LoginResponse>>;

    public sealed class RefreshTokenCommandValidator : AbstractValidator<RefreshTokenCommand>
    {
        public RefreshTokenCommandValidator()
        {
            RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(512);
        }
    }

    public sealed class RefreshTokenCommandHandler
        : IRequestHandler<RefreshTokenCommand, Result<LoginResponse>>
    {
        private readonly IUnitOfWork _uow;
        private readonly IAdministrationStore _administration;
        private readonly ITokenService _tokens;
        private readonly TimeProvider _timeProvider;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;

        public RefreshTokenCommandHandler(
            IUnitOfWork uow,
            ITokenService tokens,
            TimeProvider timeProvider, Microsoft.Extensions.Configuration.IConfiguration configuration, IAdministrationStore administration)
        {
            _uow = uow;
            _administration = administration;
            _tokens = tokens;
            _timeProvider = timeProvider;
            _configuration = configuration;
        }

        public async Task<Result<LoginResponse>> Handle(
            RefreshTokenCommand request,
            CancellationToken cancellationToken)
        {
            string hash = _tokens.HashRefreshToken(request.RefreshToken);
            UserSession? existing = await _uow.UserSessions.GetByRefreshTokenHashAsync(hash);

            if (existing is null)
            {
                return Result<LoginResponse>.Failure(AuthErrors.InvalidRefreshToken);
            }

            DateTimeOffset now = _timeProvider.GetUtcNow();

            // A revoked token being presented again is a reuse signal. Revoke every
            // active session for the user so a stolen token family cannot continue.
            if (existing.RevokedAt is not null)
            {
                if (!existing.ClosedByUser) await _uow.UserSessions.RevokeAllActiveForUserAsync(existing.UserId, now);
                return Result<LoginResponse>.Failure(AuthErrors.InvalidRefreshToken);
            }

            if (existing.RefreshTokenExpiresAt <= now)
            {
                await _uow.UserSessions.TryRevokeAsync(existing.Id, existing.UserId, now);
                return Result<LoginResponse>.Failure(AuthErrors.InvalidRefreshToken);
            }

            UserCredentials? user = await _uow.Users.GetCredentialsByIdAsync(existing.UserId);
            if (user is null || !user.IsActive ||
                (string.Equals(_configuration["Authentication:RequireVerifiedEmail"], "true", StringComparison.OrdinalIgnoreCase) && !user.EmailVerified))
            {
                await _uow.UserSessions.TryRevokeAsync(existing.Id, existing.UserId, now);
                return Result<LoginResponse>.Failure(AuthErrors.InvalidCredentials);
            }

            if (existing.TenantId is null)
                return await RefreshPlatformAsync(existing, user, now);

            TenantMembership? membership =
                await _uow.TenantUsers.GetMembershipAsync(existing.UserId, existing.TenantId.Value);

            if (membership is null)
            {
                await _uow.UserSessions.TryRevokeAsync(existing.Id, existing.UserId, now);
                return Result<LoginResponse>.Failure(AuthErrors.TenantNotMember);
            }

            bool holder=await _administration.IsBillingHolderAsync(membership.TenantId,user.Id);
            bool billingOnly=!membership.IsTenantActive && await _administration.IsBillingHolderAsync(membership.TenantId,user.Id,restricted:true);
            if (!membership.IsTenantActive && !billingOnly)
            {
                await _uow.UserSessions.TryRevokeAsync(existing.Id, existing.UserId, now);
                return Result<LoginResponse>.Failure(AuthErrors.TenantInactive);
            }

            if (membership.RoleId is null || !membership.IsRoleActive)
            {
                await _uow.UserSessions.TryRevokeAsync(existing.Id, existing.UserId, now);
                return Result<LoginResponse>.Failure(AuthErrors.RoleInactive);
            }

            Guid roleId = membership.RoleId.Value;
            IReadOnlyList<string> permissions =
                billingOnly ? Array.Empty<string>() : await _uow.Roles.GetMemberPermissionCodesAsync(membership.TenantId, user.Id);

            Guid newSessionId = Guid.NewGuid();
            RefreshTokenSecret refresh = _tokens.CreateRefreshToken(now);
            AccessToken access = _tokens.CreateAccessToken(
                newSessionId,
                user.Id,
                user.Email,
                user.FullName,
                membership.TenantId,
                roleId,
                membership.RoleName!);

            var newSession = new UserSession
            {
                Id = newSessionId,
                UserId = user.Id,
                TenantId = membership.TenantId,
                RefreshTokenHash = refresh.Hash,
                RefreshTokenExpiresAt = refresh.ExpiresAt,
                CreatedAt = now,
                IpAddress = existing.IpAddress,
                UserAgent = existing.UserAgent,
                SessionFamilyId = existing.SessionFamilyId ?? existing.Id, SessionStartedAt = existing.SessionStartedAt,
                ClientPlatform = existing.ClientPlatform, ClientOs = existing.ClientOs, ClientBrowser = existing.ClientBrowser
            };

            await _uow.BeginTransactionAsync();
            try
            {
                bool revoked = await _uow.UserSessions.TryRevokeAsync(
                    existing.Id,
                    existing.UserId,
                    now,
                    newSessionId,
                    _uow.Transaction);

                if (!revoked)
                {
                    await _uow.RollbackAsync();
                    if ((await _uow.UserSessions.GetByRefreshTokenHashAsync(existing.RefreshTokenHash))?.ClosedByUser != true)
                        await _uow.UserSessions.RevokeAllActiveForUserAsync(existing.UserId, now);
                    return Result<LoginResponse>.Failure(AuthErrors.InvalidRefreshToken);
                }

                await _uow.UserSessions.AddAsync(newSession, _uow.Transaction);

                var audit = AuditLog.Create(
                    membership.TenantId,
                    user.Id,
                    AuditActions.Login,
                    "UserSession",
                    newSessionId,
                    null,
                    JsonSerializer.Serialize(new
                    {
                        refreshed = true,
                        previousSessionId = existing.Id,
                        sessionId = newSessionId
                    }));

                await _uow.AuditLogs.SaveAsync(audit, _uow.Transaction);
                await _uow.CommitAsync();
            }
            catch
            {
                await _uow.RollbackAsync();
                throw;
            }

            return Result<LoginResponse>.Success(new LoginResponse(
                RequiresTenantSelection: false,
                access.Value,
                access.ExpiresAt,
                refresh.Value,
                refresh.ExpiresAt,
                new UserSummary(user.Id, user.Email, user.FullName),
                new TenantSummary(
                    membership.TenantId,
                    membership.TenantName,
                    roleId,
                    membership.RoleName!,
                    permissions),
                Array.Empty<TenantOption>(), CanManageSubscription:holder, IsBillingOnly:billingOnly));
        }

        private async Task<Result<LoginResponse>> RefreshPlatformAsync(UserSession existing, UserCredentials user, DateTimeOffset now)
        {
            if (!user.EmailVerified || !await _administration.IsPlatformAdminAsync(user.Id))
            {
                await _uow.UserSessions.TryRevokeAsync(existing.Id, existing.UserId, now);
                return Result<LoginResponse>.Failure(AuthErrors.InvalidRefreshToken);
            }
            var id = Guid.NewGuid();
            var refresh = _tokens.CreateRefreshToken(now);
            var access = _tokens.CreatePlatformAccessToken(id, user.Id, user.Email, user.FullName);
            await _uow.BeginTransactionAsync();
            try
            {
                if (!await _uow.UserSessions.TryRevokeAsync(existing.Id, user.Id, now, id, _uow.Transaction))
                {
                    await _uow.RollbackAsync();
                    if ((await _uow.UserSessions.GetByRefreshTokenHashAsync(existing.RefreshTokenHash))?.ClosedByUser != true)
                        await _uow.UserSessions.RevokeAllActiveForUserAsync(user.Id, now);
                    return Result<LoginResponse>.Failure(AuthErrors.InvalidRefreshToken);
                }
                await _uow.UserSessions.AddAsync(new UserSession
                {
                    Id = id, UserId = user.Id, TenantId = null, RefreshTokenHash = refresh.Hash,
                    RefreshTokenExpiresAt = refresh.ExpiresAt, CreatedAt = now,
                    IpAddress = existing.IpAddress, UserAgent = existing.UserAgent,
                SessionFamilyId = existing.SessionFamilyId ?? existing.Id, SessionStartedAt = existing.SessionStartedAt,
                ClientPlatform = existing.ClientPlatform, ClientOs = existing.ClientOs, ClientBrowser = existing.ClientBrowser
                }, _uow.Transaction);
                await _uow.UserSessions.AuditPlatformSessionAsync(user.Id, id, "session-refresh", _uow.Transaction);
                await _uow.CommitAsync();
            }
            catch { await _uow.RollbackAsync(); throw; }
            return Result<LoginResponse>.Success(new LoginResponse(false, access.Value, access.ExpiresAt,
                refresh.Value, refresh.ExpiresAt, new(user.Id, user.Email, user.FullName), null,
                Array.Empty<TenantOption>(), IsPlatformSession: true));
        }
    }
}
