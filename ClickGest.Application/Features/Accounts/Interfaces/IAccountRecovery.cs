namespace ClickGest.Application.Features.Accounts;

public interface IAccountRecovery
{
    Task RequestAsync(string email, string purpose);
    Task<bool> RedeemAsync(string token, string purpose, string? newPassword = null);
}
