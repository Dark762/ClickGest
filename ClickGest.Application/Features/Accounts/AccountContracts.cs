namespace ClickGest.Application.Features.Accounts;

public sealed record AccountEmailRequest(string Email);
public sealed record AccountVerificationRequest(string Token);
public sealed record AccountResetRequest(string Token, string NewPassword);
public interface IAccountTokenDelivery
{
    bool IsConfigured { get; }
    Task SendAsync(string email, string purpose, string token);
}
public interface IAccountRecovery
{
    Task RequestAsync(string email, string purpose);
    Task<bool> RedeemAsync(string token, string purpose, string? newPassword = null);
}
