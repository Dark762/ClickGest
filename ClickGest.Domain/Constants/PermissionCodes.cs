namespace ClickGest.Domain.Constants;

public static class PermissionCodes
{
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string TenantManage = "tenant.manage";
    public static readonly IReadOnlyList<string> All =
        [RolesRead, RolesManage, UsersRead, UsersManage, TenantManage];
}
