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
    public const string InventoryRead = "inventory.read";
    public const string InventoryManage = "inventory.manage";
    public const string OrdersRead = "orders.read";
    public const string OrdersManage = "orders.manage";
    public const string DeliveryNotesRead = "delivery_notes.read";
    public const string DeliveryNotesManage = "delivery_notes.manage";
    public const string CollectionsRead = "collections.read";
    public const string CollectionsManage = "collections.manage";
    public const string ReportsRead = "reports.read";
    public const string ReportsExport = "reports.export";
    public static readonly IReadOnlyList<string> All =
        [RolesRead, RolesManage, UsersRead, UsersManage, TenantManage, CatalogRead, CatalogManage, ClientsRead, ClientsManage, SuppliersRead, SuppliersManage, InventoryRead, InventoryManage, OrdersRead, OrdersManage, DeliveryNotesRead, DeliveryNotesManage, CollectionsRead, CollectionsManage, ReportsRead, ReportsExport];
}
