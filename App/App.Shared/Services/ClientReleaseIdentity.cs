namespace App.Shared.Services;

/// <summary>Build-defined identity, not a browser or viewport guess.</summary>
public sealed record ClientReleaseIdentity(string Platform, string Channel, string Version,
    Func<Task<bool>>? OpenUpdate = null)
{
    public ClientVersionReport? Report => ReleasePolicy.ValidTarget(Platform,Channel) &&
        ReleasePolicy.Normalize(Version) is { } normalized ? new(Platform,Channel,normalized) : null;
    public bool CanRequireUpdate => Channel == "stable" && (Platform is "windows" or "android") && OpenUpdate is not null;
}
