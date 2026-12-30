namespace App.Shared.Services;

public enum WebPortalDestination { Register, Verification, Onboarding, Subscription, Invitation, Downloads, ResetPassword }

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class WebOnlyPageAttribute(WebPortalDestination destination) : Attribute
{
    public WebPortalDestination Destination { get; } = destination;
}

/// <summary>Trusted host configuration only. No session credentials or inbound tokens are handed to the browser.</summary>
public sealed class NativeWebPortal(string? configuredOrigin = null, Func<Uri, Task<bool>>? openBrowser = null)
{
    public static Uri? ValidateOrigin(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) ||
            !string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)) return null;
        return uri;
    }
    private readonly Uri? origin = ValidateOrigin(configuredOrigin);
    public bool Available => origin is not null && openBrowser is not null;
    public Uri? Destination(WebPortalDestination destination) => origin is null ? null : new Uri(origin, destination switch
    {
        WebPortalDestination.Register => "/register",
        WebPortalDestination.Verification => "/account/verification",
        WebPortalDestination.Onboarding => "/login",
        WebPortalDestination.Subscription => "/settings/subscription",
        WebPortalDestination.ResetPassword => "/account/recovery",
        WebPortalDestination.Invitation => "/login", // Open the original email link separately; never forward its token.
        WebPortalDestination.Downloads => "/settings/downloads",
        _ => "/login"
    });
    public async Task<bool> OpenAsync(WebPortalDestination destination)
    {
        if (Destination(destination) is not { } target || openBrowser is null) return false;
        try { return await openBrowser(target); }
        catch { return false; }
    }

    public static WebOnlyPageAttribute? Restriction(Type pageType) =>
        Attribute.GetCustomAttribute(pageType, typeof(WebOnlyPageAttribute)) as WebOnlyPageAttribute;

    public static string AuthenticatedRoute(bool platform, bool billing) =>
        platform ? "/admin/platform" : billing ? "/settings/subscription" : "/main";

    public static string LoginResultRoute(AuthReply reply) =>
        reply.RequiresOnboarding ? "/onboarding" : AuthenticatedRoute(reply.IsPlatformSession, reply.IsBillingOnly);
}
