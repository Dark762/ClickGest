namespace ClickGest.Application.Features.Accounts;

public interface IProgressiveRegistration
{
    Task RequestAsync(string email, string password);
    Task<bool> VerifyAsync(string email, string password, string token);
    Task<string?> IssueSessionAsync(Guid userId, string password);
    Task<OnboardingProfile?> GetProfileAsync(string token);
    Task<bool> SaveProfileAsync(string token, string fullName);
    Task<RegistrationCatalog> GetCatalogAsync();
    Task<BusinessSetupResult> CreateBusinessAsync(string token, BusinessSetup request);
    Task RevokeAsync(string token);
}
