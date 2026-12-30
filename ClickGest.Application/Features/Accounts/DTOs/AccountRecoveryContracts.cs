namespace ClickGest.Application.Features.Accounts;

public sealed record AccountEmailRequest(string Email);

public sealed record AccountVerificationRequest(string Token);

public sealed record AccountResetRequest(string Token, string NewPassword);
