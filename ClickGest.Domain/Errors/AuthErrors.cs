using ClickGest.Shared.Results;

namespace ClickGest.Domain.Errors
{
    public static class AuthErrors
    {
        /// <summary>
        /// Same error for unknown email, wrong password and inactive user. The API must
        /// never reveal whether an account exists.
        /// </summary>
        public static readonly Error InvalidCredentials =
            new("Auth.InvalidCredentials", "Credenciales no validas.", ErrorType.Failure);

        public static readonly Error InvalidRefreshToken =
            new("Auth.InvalidRefreshToken", "La sesion no es valida o ha caducado.", ErrorType.Failure);

        public static readonly Error TenantRequired =
            new("Auth.TenantRequired", "Selecciona una empresa para continuar.", ErrorType.Failure);

        public static readonly Error TenantNotMember =
            new("Auth.TenantNotMember", "No tienes acceso a la empresa seleccionada.", ErrorType.Failure);

        public static readonly Error NoTenantAccess =
            new("Auth.NoTenantAccess", "No hay una empresa activa asociada a este usuario.", ErrorType.Failure);

        public static readonly Error TenantInactive =
            new("Auth.TenantInactive", "La empresa seleccionada no esta activa.", ErrorType.Failure);

        public static readonly Error RoleInactive =
            new("Auth.RoleInactive", "El rol asignado no esta activo.", ErrorType.Failure);
    }
}
