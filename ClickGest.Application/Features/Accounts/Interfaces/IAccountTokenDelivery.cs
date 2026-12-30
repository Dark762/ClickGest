namespace ClickGest.Application.Features.Accounts;

public interface IAccountTokenDelivery
{
    bool IsConfigured { get; }
    Task SendAsync(string email, string purpose, string token);
}
