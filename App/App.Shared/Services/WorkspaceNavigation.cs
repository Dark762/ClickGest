namespace App.Shared.Services;

public static class WorkspaceNavigation
{
    public static bool ShowCatalog(AuthSession s) => !s.IsPlatformSession && s.Has("catalog.read");
    public static bool ShowClients(AuthSession s) => !s.IsPlatformSession && !s.IsBillingOnly && s.Has("clients.read");
    public static bool ShowSuppliers(AuthSession s) => !s.IsPlatformSession && !s.IsBillingOnly && s.Has("suppliers.read");
    public static bool ShowTeam(AuthSession s) => !s.IsPlatformSession && (s.Has("users.read") || s.Has("roles.read"));
    public static bool ShowSubscription(AuthSession s) => !s.IsPlatformSession && s.CanManageSubscription;
    public static bool ShowPersonal(AuthSession s) => !s.IsBillingOnly;
}
