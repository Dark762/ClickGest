using ClickGest.Domain.Constants;

namespace ClickGest.Application.Features.Administration;

/// <summary>Platform-owned catalog. Only implemented tenant permissions may be delegated.
/// Extend alongside actual module authorization and subscription entitlements.</summary>
public static class RoleCatalog
{
    public static IReadOnlyList<RolePermissionDto> Permissions { get; } =
    [
        new(PermissionCodes.RolesRead, "Roles", "Consultar", "Ver los perfiles de acceso de la empresa.", true),
        new(PermissionCodes.RolesManage, "Roles", "Gestionar", "Crear y modificar roles. Disponible en los perfiles estándar Propietario y Administrador.", false),
        new(PermissionCodes.UsersRead, "Equipo", "Consultar", "Consultar miembros e invitaciones de la empresa.", true),
        new(PermissionCodes.UsersManage, "Equipo", "Gestionar", "Invitar, asignar roles y revocar accesos. Disponible en los perfiles estándar Propietario y Administrador.", false),
        new(PermissionCodes.TenantManage, "Empresa", "Gestionar", "Configuración administrativa. Disponible en los perfiles estándar Propietario y Administrador.", false),
        new(PermissionCodes.CatalogRead, "Catálogo", "Consultar", "Ver productos, categorías y precios comerciales.", true),
        new(PermissionCodes.CatalogManage, "Catálogo", "Gestionar", "Crear, actualizar y archivar productos y categorías. Requiere también consultar catálogo.", true),
        new(PermissionCodes.ClientsRead, "Clientes", "Consultar", "Ver clientes comerciales.", true),
        new(PermissionCodes.ClientsManage, "Clientes", "Gestionar", "Crear, editar y archivar clientes comerciales.", true),
        new(PermissionCodes.SuppliersRead, "Proveedores", "Consultar", "Ver proveedores.", true),
        new(PermissionCodes.SuppliersManage, "Proveedores", "Gestionar", "Crear, editar y archivar proveedores.", true),
        new(PermissionCodes.InventoryRead, "Inventario", "Consultar", "Consultar existencias, lotes y movimientos.", true),
        new(PermissionCodes.InventoryManage, "Inventario", "Gestionar", "Recepcionar, ajustar y bloquear lotes.", true),
        new(PermissionCodes.OrdersRead, "Pedidos", "Consultar", "Consultar pedidos y reservas.", true),
        new(PermissionCodes.OrdersManage, "Pedidos", "Gestionar", "Crear, preparar y cancelar pedidos.", true),
        new(PermissionCodes.DeliveryNotesRead, "Albaranes", "Consultar", "Consultar albaranes comerciales no fiscales.", true),
        new(PermissionCodes.DeliveryNotesManage, "Albaranes", "Gestionar", "Confirmar entrega y devolución.", true),
        new(PermissionCodes.CollectionsRead, "Cobros", "Consultar", "Consultar pagos comerciales.", true),
        new(PermissionCodes.CollectionsManage, "Cobros", "Gestionar", "Registrar cobros.", true),
        new(PermissionCodes.ReportsRead, "Informes", "Consultar", "Consultar indicadores autorizados.", true),
        new(PermissionCodes.ReportsExport, "Informes", "Exportar", "Exportar operaciones autorizadas.", true)
    ];
    public static IReadOnlyList<FutureRoleDto> FutureRoles { get; } =
    [
        new("Comercial", "Clientes, presupuestos y ventas."),
        new("Almacén", "Productos, inventario y movimientos."),
        new("Compras", "Proveedores y pedidos de compra."),
        new("Contabilidad", "Control económico y exportaciones; facturación fiscal en fases posteriores."),
        new("Cajero", "Cobros y operaciones de caja.")
    ];
    public static bool IsValid(CreateRoleRequest request) =>
        !string.IsNullOrWhiteSpace(request.Name) && request.Name.Trim().Length <= 50 &&
        !request.Name.Trim().Equals(RoleNames.Owner, StringComparison.OrdinalIgnoreCase) &&
        !request.Name.Trim().Equals("Propietario", StringComparison.OrdinalIgnoreCase) &&
        !request.Name.Trim().StartsWith("CG:", StringComparison.OrdinalIgnoreCase) &&
        (request.Description?.Trim().Length ?? 0) <= 255 &&
        request.Permissions is not null &&
        (!request.Permissions.Contains(PermissionCodes.CatalogManage) || request.Permissions.Contains(PermissionCodes.CatalogRead)) &&
        (!request.Permissions.Contains(PermissionCodes.ClientsManage) || request.Permissions.Contains(PermissionCodes.ClientsRead)) &&
        (!request.Permissions.Contains(PermissionCodes.SuppliersManage) || request.Permissions.Contains(PermissionCodes.SuppliersRead)) &&
        (!request.Permissions.Contains(PermissionCodes.InventoryManage) || request.Permissions.Contains(PermissionCodes.InventoryRead)) &&
        (!request.Permissions.Contains(PermissionCodes.OrdersManage) || request.Permissions.Contains(PermissionCodes.OrdersRead)) &&
        (!request.Permissions.Contains(PermissionCodes.DeliveryNotesManage) || request.Permissions.Contains(PermissionCodes.DeliveryNotesRead)) &&
        (!request.Permissions.Contains(PermissionCodes.CollectionsManage) || request.Permissions.Contains(PermissionCodes.CollectionsRead)) &&
        (!request.Permissions.Contains(PermissionCodes.ReportsExport) || request.Permissions.Contains(PermissionCodes.ReportsRead)) &&
        request.Permissions.All(code => Permissions.Any(p => p.Assignable && p.Code == code));
}
