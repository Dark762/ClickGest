using ClickGest.Application.Common;
using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Results;
using MediatR;
using System.Text.Json;

namespace ClickGest.Application.Features.Auth.Logout
{
    public sealed record LogoutCommand : IRequest<Result<bool>>;

    public sealed class LogoutCommandHandler : IRequestHandler<LogoutCommand, Result<bool>>
    {
        private readonly IUnitOfWork _uow;
        private readonly ITenantContext _tenant;
        private readonly TimeProvider _timeProvider;

        public LogoutCommandHandler(
            IUnitOfWork uow,
            ITenantContext tenant,
            TimeProvider timeProvider)
        {
            _uow = uow;
            _tenant = tenant;
            _timeProvider = timeProvider;
        }

        public async Task<Result<bool>> Handle(LogoutCommand request, CancellationToken cancellationToken)
        {
            if (!_tenant.IsResolved && !_tenant.IsPlatformSession && !_tenant.IsBillingOnly)
            {
                return Result<bool>.Failure(TenantErrors.NotResolved);
            }

            DateTimeOffset now = _timeProvider.GetUtcNow();

            await _uow.BeginTransactionAsync();
            try
            {
                bool revoked = await _uow.UserSessions.TryRevokeAsync(
                    _tenant.SessionId,
                    _tenant.UserId,
                    now,
                    null,
                    _uow.Transaction);

                if (revoked && _tenant.IsPlatformSession)
                    await _uow.UserSessions.AuditPlatformSessionAsync(_tenant.UserId, _tenant.SessionId, "session-logout", _uow.Transaction);
                else if (revoked)
                {
                    var audit = AuditLog.Create(
                        _tenant.TenantId,
                        _tenant.UserId,
                        AuditActions.Logout,
                        "UserSession",
                        _tenant.SessionId,
                        null,
                        JsonSerializer.Serialize(new { sessionId = _tenant.SessionId }));

                    await _uow.AuditLogs.SaveAsync(audit, _uow.Transaction);
                }

                await _uow.CommitAsync();
            }
            catch
            {
                await _uow.RollbackAsync();
                throw;
            }

            // Logout is idempotent: an already revoked session still returns success.
            return Result<bool>.Success(true);
        }
    }
}
