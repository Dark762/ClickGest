using MudBlazor;

namespace App.Shared.Components;

/// <summary>A user-facing operation result, independent of the page that produced it.</summary>
public sealed record FeedbackMessage(Severity Severity,string Title,string Text,string? Detail=null);
