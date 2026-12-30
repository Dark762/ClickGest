namespace ClickGest.Application.Features.Accounts;

public sealed record MySession(Guid Id, DateTime CreatedAt, DateTime ExpiresAt, bool Current, string? ClientPlatform, string? ClientOs, string? ClientBrowser, DateTime? StartedAt);

public sealed record ChangeMyPassword(string CurrentPassword, string NewPassword);
