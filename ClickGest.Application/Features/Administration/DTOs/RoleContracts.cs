namespace ClickGest.Application.Features.Administration;

public sealed record CreateRoleRequest(string Name, string[] Permissions, string? Description = null);

public sealed record RoleDetailDto(Guid Id, string Name, string? Description, bool IsActive, string? TemplateCode, string[] Permissions, int? MemberCount = null, int? PendingInvitationCount = null, bool? HasUsageHistory = null, DateTime? CreatedAt = null);

public sealed record RolePermissionDto(string Code, string Module, string Label, string Description, bool Assignable);

public sealed record FutureRoleDto(string Name, string Description);

public sealed record RoleCatalogDto(IReadOnlyList<RoleDetailDto> Roles, IReadOnlyList<RolePermissionDto> Permissions, IReadOnlyList<FutureRoleDto> FutureRoles);

public sealed record SetRoleStateRequest(bool IsActive);

public enum RoleStateResult { Updated, Invalid, InUse }
