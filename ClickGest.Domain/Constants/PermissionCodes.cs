namespace ClickGest.Domain.Constants;

public static class PermissionCodes
{
    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string UsersRead = "users.read";
    public const string UsersManage = "users.manage";
    public const string TenantManage = "tenant.manage";
    public const string CatalogRead = "catalog.read";
    public const string CatalogManage = "catalog.manage";
    public const string ClientsRead = "clients.read";
    public const string ClientsManage = "clients.manage";
    public const string SuppliersRead = "suppliers.read";
    public const string SuppliersManage = "suppliers.manage";
    public static readonly IReadOnlyList<string> All =
        [RolesRead, RolesManage, UsersRead, UsersManage, TenantManage, CatalogRead, CatalogManage, ClientsRead, ClientsManage, SuppliersRead, SuppliersManage];
}
