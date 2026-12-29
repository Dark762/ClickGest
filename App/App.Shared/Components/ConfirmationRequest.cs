namespace App.Shared.Components;

/// <summary>Describes a consequential action before any mutation is performed.</summary>
public sealed record ConfirmationRequest(string Title, string Text, string ConfirmLabel = "Confirmar", bool Destructive = false, string? Detail = null);
