using ClickGest.Application.Common;
using ClickGest.Application.Features.Administration;
using ClickGest.Domain.Constants;
using ClickGest.Domain.Entities;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Domain.ReadModels;
using ClickGest.Shared.Common;
using ClickGest.Shared.Results;
using FluentValidation;
using MediatR;
using System.Text.Json;

namespace ClickGest.Application.Features.Auth.Login
{
    public sealed record LoginCommand(
        string Email,
        string Password,
        Guid? TenantId = null,
        string? IpAddress = null,
        string? UserAgent = null,
        bool CompanyAccess = false, string? ClientPlatform = null, string? ClientOs = null, string? ClientBrowser = null) : IRequest<Result<LoginResponse>>;

    public sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
    {
        public LoginCommandValidator()
        {
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(150);
            RuleFor(x => x.Password).NotEmpty().Must(value => value is not null && System.Text.Encoding.UTF8.GetByteCount(value) <= 72);
            RuleFor(x => x.IpAddress).MaximumLength(64);
            RuleFor(x => x.UserAgent).MaximumLength(512);
        }
    }

    public sealed class LoginCommandHandler : IRequestHandler<LoginCommand, Result<LoginResponse>>
    {
        // Valid BCrypt hash used only to keep verification time similar when the email
        // does not exist. It is not a real account and the password is irrelevant.
        private static readonly string DummyHash =
            BCrypt.Net.BCrypt.HashPassword("ClickGest.Dummy.Password", 12);

        private readonly IUnitOfWork _uow;
        private readonly IAdministrationStore _administration;
        private readonly IPasswordHasher _hasher;
        private readonly ITokenService _tokens;
        private readonly TimeProvider _timeProvider;
        private readonly Microsoft.Extensions.Logging.ILogger<LoginCommandHandler> _logger;
        private readonly Microsoft.Extensions.Configuration.IConfiguration _configuration;

        public LoginCommandHandler(
            IUnitOfWork uow,
            IPasswordHasher hasher,
            ITokenService tokens,
            TimeProvider timeProvider, Microsoft.Extensions.Logging.ILogger<LoginCommandHandler> logger, Microsoft.Extensions.Configuration.IConfiguration configuration, IAdministrationStore administration)
        {
            _uow = uow;
            _administration = administration;
            _hasher = hasher;
            _tokens = tokens;
            _timeProvider = timeProvider;
            _logger = logger;
            _configuration = configuration;
        }

        public async Task<Result<LoginResponse>> Handle(LoginCommand request, CancellationToken cancellationToken)
        {
            string email = request.Email.Trim().ToLowerInvariant();
            UserCredentials? user = await _uow.Users.GetCredentialsByEmailAsync(email);

            // Always run BCrypt, even for unknown emails, to reduce account enumeration
            // through response timing.
            bool passwordValid = _hasher.Verify(request.Password, user?.PasswordHash ?? DummyHash);

            if (user is null || !user.IsActive || !passwordValid ||
                (string.Equals(_configuration["Authentication:RequireVerifiedEmail"], "true", StringComparison.OrdinalIgnoreCase) && !user.EmailVerified))
            {
                Microsoft.Extensions.Logging.LoggerExtensions.LogWarning(_logger, "Authentication failed");
                return Result<LoginResponse>.Failure(AuthErrors.InvalidCredentials);
            }

            // Explicit tenant selection or company mode always follows normal ERP checks.
            // Only a verified, provisioned platform operator may receive a tenantless session.
            if (!request.CompanyAccess && request.TenantId is null && user.EmailVerified &&
                await _administration.IsPlatformAdminAsync(user.Id))
                return await CreatePlatformSessionAsync(user, request);

            IReadOnlyList<TenantMembership> memberships =
                await _uow.TenantUsers.GetMembershipsByUserIdAsync(user.Id);

            if (memberships.Count == 0)
            {
                return user.EmailVerified && request.TenantId is null
                    ? Result<LoginResponse>.Success(LoginResponse.OnboardingRequired(new(user.Id, user.Email, user.FullName)))
                    : Result<LoginResponse>.Failure(AuthErrors.NoTenantAccess);
            }

            TenantMembership? selected = request.TenantId is Guid requestedTenantId
                ? memberships.FirstOrDefault(m => m.TenantId == requestedTenantId)
                : memberships.Count == 1 ? memberships[0] : null;

            if (request.TenantId is not null && selected is null)
            {
                return Result<LoginResponse>.Failure(AuthErrors.TenantNotMember);
            }

            var userSummary = new UserSummary(user.Id, user.Email, user.FullName);

            if (selected is null)
            {
                var available = new List<TenantMembership>();
                foreach(var m in memberships)
                    if(m.IsUsable || await _administration.IsBillingHolderAsync(m.TenantId,user.Id,restricted:true)) available.Add(m);
                var options = available
                    .Select(m => new TenantOption(m.TenantId, m.TenantName, m.RoleId!.Value, m.RoleName!))
                    .ToList();

                if (options.Count == 0)
                {
                    return Result<LoginResponse>.Failure(AuthErrors.NoTenantAccess);
                }

                return Result<LoginResponse>.Success(LoginResponse.SelectionRequired(userSummary, options));
            }

            bool holder=await _administration.IsBillingHolderAsync(selected.TenantId,user.Id);
            bool billingOnly=!selected.IsTenantActive && await _administration.IsBillingHolderAsync(selected.TenantId,user.Id,restricted:true);
            if (!selected.IsTenantActive && !billingOnly)
            {
                return Result<LoginResponse>.Failure(AuthErrors.TenantInactive);
            }

            if (selected.RoleId is null || !selected.IsRoleActive)
            {
                return Result<LoginResponse>.Failure(AuthErrors.RoleInactive);
            }

            Guid roleId = selected.RoleId.Value;
            IReadOnlyList<string> permissions =
                billingOnly ? Array.Empty<string>() : await _uow.Roles.GetMemberPermissionCodesAsync(selected.TenantId, user.Id);

            DateTimeOffset now = _timeProvider.GetUtcNow();
            Guid sessionId = Guid.NewGuid();
            RefreshTokenSecret refresh = _tokens.CreateRefreshToken(now);
            AccessToken access = _tokens.CreateAccessToken(
                sessionId,
                user.Id,
                user.Email,
                user.FullName,
                selected.TenantId,
                roleId,
                selected.RoleName!);

            var session = new UserSession
            {
                Id = sessionId,
                UserId = user.Id,
                TenantId = selected.TenantId,
                RefreshTokenHash = refresh.Hash,
                RefreshTokenExpiresAt = refresh.ExpiresAt,
                CreatedAt = now,
                IpAddress = Truncate(request.IpAddress, 64),
                UserAgent = Truncate(request.UserAgent, 512),
                SessionFamilyId = sessionId, SessionStartedAt = now,
                ClientPlatform = Allowed(request.ClientPlatform, "web", "mobile", "desktop"),
                ClientOs = Allowed(request.ClientOs, "Windows", "macOS", "Linux", "Android", "iOS"),
                ClientBrowser = Allowed(request.ClientBrowser, "Chrome", "Edge", "Firefox", "Safari", "Opera")
            };

            await _uow.BeginTransactionAsync();
            try
            {
                await _uow.UserSessions.AddAsync(session, _uow.Transaction);

                var audit = AuditLog.Create(
                    selected.TenantId,
                    user.Id,
                    AuditActions.Login,
                    "UserSession",
                    sessionId,
                    null,
                    JsonSerializer.Serialize(new
                    {
                        tenantId = selected.TenantId,
                        roleId,
                        sessionId,
                        ipAddress = request.IpAddress,
                        userAgent = request.UserAgent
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
                userSummary,
                new TenantSummary(selected.TenantId, selected.TenantName, roleId, selected.RoleName!, permissions),
                Array.Empty<TenantOption>(), CanManageSubscription:holder, IsBillingOnly:billingOnly));
        }

        private async Task<Result<LoginResponse>> CreatePlatformSessionAsync(UserCredentials user, LoginCommand request)
        {
            var now = _timeProvider.GetUtcNow();
            var id = Guid.NewGuid();
            var refresh = _tokens.CreateRefreshToken(now);
            var access = _tokens.CreatePlatformAccessToken(id, user.Id, user.Email, user.FullName);
            await _uow.BeginTransactionAsync();
            try
            {
                await _uow.UserSessions.AddAsync(new UserSession
                {
                    Id = id, UserId = user.Id, TenantId = null, RefreshTokenHash = refresh.Hash,
                    RefreshTokenExpiresAt = refresh.ExpiresAt, CreatedAt = now,
                    IpAddress = Truncate(request.IpAddress, 64), UserAgent = Truncate(request.UserAgent, 512),
                SessionFamilyId = id, SessionStartedAt = now,
                ClientPlatform = Allowed(request.ClientPlatform, "web", "mobile", "desktop"),
                ClientOs = Allowed(request.ClientOs, "Windows", "macOS", "Linux", "Android", "iOS"),
                ClientBrowser = Allowed(request.ClientBrowser, "Chrome", "Edge", "Firefox", "Safari", "Opera")
                }, _uow.Transaction);
                await _uow.UserSessions.AuditPlatformSessionAsync(user.Id, id, "session-login", _uow.Transaction);
                await _uow.CommitAsync();
            }
            catch { await _uow.RollbackAsync(); throw; }
            return Result<LoginResponse>.Success(new LoginResponse(false, access.Value, access.ExpiresAt,
                refresh.Value, refresh.ExpiresAt, new(user.Id, user.Email, user.FullName), null,
                Array.Empty<TenantOption>(), IsPlatformSession: true));
        }

        private static string? Allowed(string? value, params string[] choices) => choices.Contains(value, StringComparer.Ordinal) ? value : null;

        private static string? Truncate(string? value, int maxLength) =>
            value is null ? null : value.Length <= maxLength ? value : value[..maxLength];
    }
}
