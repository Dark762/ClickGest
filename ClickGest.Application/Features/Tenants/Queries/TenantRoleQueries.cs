using ClickGest.Application.Common;
using ClickGest.Domain.Errors;
using ClickGest.Domain.Interfaces;
using ClickGest.Shared.Results;
using MediatR;

namespace ClickGest.Application.Features.Tenants.Queries
{
    public sealed record TenantRoleDto(Guid Id, string Name, string? Description, bool IsActive);

    public sealed record GetTenantRolesQuery : IRequest<Result<IReadOnlyList<TenantRoleDto>>>;

    public sealed class GetTenantRolesQueryHandler
        : IRequestHandler<GetTenantRolesQuery, Result<IReadOnlyList<TenantRoleDto>>>
    {
        private readonly ITenantContext _tenant;
        private readonly IRoleRepository _roles;

        public GetTenantRolesQueryHandler(ITenantContext tenant, IRoleRepository roles)
        {
            _tenant = tenant;
            _roles = roles;
        }

        public async Task<Result<IReadOnlyList<TenantRoleDto>>> Handle(
            GetTenantRolesQuery request,
            CancellationToken cancellationToken)
        {
            if (!_tenant.IsResolved || !_tenant.Permissions.Contains(ClickGest.Domain.Constants.PermissionCodes.RolesRead))
            {
                return Result<IReadOnlyList<TenantRoleDto>>.Failure(TenantErrors.NotResolved);
            }

            var roles = await _roles.GetAllForTenantAsync(_tenant.TenantId);

            IReadOnlyList<TenantRoleDto> result = roles
                .Select(r => new TenantRoleDto(r.Id, r.Name, r.Description, r.IsActive))
                .ToList();

            return Result<IReadOnlyList<TenantRoleDto>>.Success(result);
        }
    }

    public sealed record GetTenantRoleQuery(Guid RoleId) : IRequest<Result<TenantRoleDto>>;

    public sealed class GetTenantRoleQueryHandler
        : IRequestHandler<GetTenantRoleQuery, Result<TenantRoleDto>>
    {
        private readonly ITenantContext _tenant;
        private readonly IRoleRepository _roles;

        public GetTenantRoleQueryHandler(ITenantContext tenant, IRoleRepository roles)
        {
            _tenant = tenant;
            _roles = roles;
        }

        public async Task<Result<TenantRoleDto>> Handle(
            GetTenantRoleQuery request,
            CancellationToken cancellationToken)
        {
            if (!_tenant.IsResolved || !_tenant.Permissions.Contains(ClickGest.Domain.Constants.PermissionCodes.RolesRead))
            {
                return Result<TenantRoleDto>.Failure(TenantErrors.NotResolved);
            }

            var role = await _roles.GetByIdAsync(request.RoleId, _tenant.TenantId);

            if (role is null)
            {
                return Result<TenantRoleDto>.Failure(TenantErrors.RoleNotFound(request.RoleId));
            }

            return Result<TenantRoleDto>.Success(
                new TenantRoleDto(role.Id, role.Name, role.Description, role.IsActive));
        }
    }
}
