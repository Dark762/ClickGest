namespace App.Shared.Services;

public static class RoleDisplay
{
    public static string Label(string? role) => role switch
    {
        "Owner" => "Propietario",
        "CG:LegacyAdministrator" => "Administrador (consulta anterior)",
        "CG:Administrator" => "Administrador",
        "CG:Reader" => "Consulta",
        "CG:Employee" => "Empleado",
        null or "" => "Sin rol",
        _ => role
    };
}
