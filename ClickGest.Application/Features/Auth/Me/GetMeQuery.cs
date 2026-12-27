using ClickGest.Application.Common;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Domain.ReadModels;
using ClickGest.Shared.Results;
using MediatR;

namespace ClickGest.Application.Features.Auth.Me
{
    public sealed record GetMeQuery : IRequest<Result<MeResponse>>;

    public sealed class GetMeQueryHandler : IRequestHandler<GetMeQuery, Result<MeResponse>>
    {
        private readonly IUnitOfWork _uow;
        private readonly ITenantContext _tenant;

        public GetMeQueryHandler(IUnitOfWork uow, ITenantContext tenant)
        {
            _uow = uow;
            _tenant = tenant;
        }

        public async Task<Result<MeResponse>> Handle(GetMeQuery request, CancellationToken cancellationToken)
        {
            if (!_tenant.IsResolved && !_tenant.IsPlatformSession)
            {
                return Result<MeResponse>.Failure(TenantErrors.NotResolved);
            }

            UserCredentials? user = await _uow.Users.GetCredentialsByIdAsync(_tenant.UserId);
            if (user is null || !user.IsActive)
            {
                return Result<MeResponse>.Failure(AuthErrors.InvalidCredentials);
            }

            if (_tenant.IsPlatformSession)
                return Result<MeResponse>.Success(new MeResponse(user.Id, user.Email, user.FullName,
                    null, null, null, null, Array.Empty<string>(), _tenant.SessionId, IsPlatformSession: true));

            TenantMembership? membership =
                await _uow.TenantUsers.GetMembershipAsync(_tenant.UserId, _tenant.TenantId);

            if (membership is null || !membership.IsUsable || membership.RoleId is null)
            {
                return Result<MeResponse>.Failure(AuthErrors.TenantNotMember);
            }

            IReadOnlyList<string> permissions =
                await _uow.Roles.GetPermissionCodesAsync(membership.TenantId, membership.RoleId.Value);

            return Result<MeResponse>.Success(new MeResponse(
                user.Id,
                user.Email,
                user.FullName,
                membership.TenantId,
                membership.TenantName,
                membership.RoleId.Value,
                membership.RoleName!,
                permissions,
                _tenant.SessionId));
        }
    }
}
