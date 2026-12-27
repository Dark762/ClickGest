namespace App.Shared.Services;

/// <summary>Host-defined channel, not viewport width or user agent.</summary>
public sealed record AppearancePlatform(string Name, string? OperatingSystem = null);
