namespace App.Shared.Services;

public static class RoleDisplay
{
    public static bool IsLegacyAdministrator(string? role) => role == "CG:LegacyAdministrator";

    public static string Label(string? role) => role switch
    {
        "Owner" => "Propietario",
        "CG:LegacyAdministrator" => "Administrador anterior",
        "CG:Administrator" => "Administrador",
        "CG:Reader" => "Consulta",
        "CG:Employee" => "Empleado",
        null or "" => "Sin rol",
        _ => role
    };
}
