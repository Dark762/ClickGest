using ClickGest.Shared.Results;

namespace ClickGest.Domain.Errors
{
    public static class TenantErrors
    {
        public static readonly Error NotResolved =
            new("Tenant.NotResolved", "No se pudo resolver la empresa activa.", ErrorType.Failure);

        public static Error RoleNotFound(Guid roleId) =>
            new("Tenant.RoleNotFound", $"No existe el rol {roleId} en la empresa activa.", ErrorType.NotFound);
    }
}
