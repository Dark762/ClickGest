namespace ClickGest.Application.Features.Accounts;

public sealed record RegistrationStart(string Email, string Password);
public sealed record RegistrationVerify(string Email, string Password, string Token);
public sealed record OnboardingProfile(string Email, string FullName);
public sealed record ProfileUpdate(string FullName);
public sealed record BusinessSetup(string Name, string DocumentTypeId, string DocumentNumber, string CountryId, string? LegalName = null);
public sealed record RegistrationCountry(string Id, string Name);
public sealed record RegistrationDocument(string Id, string? CountryId, string Description);
public sealed record RegistrationCatalog(RegistrationCountry[] Countries, RegistrationDocument[] Documents);
public enum BusinessSetupResult { Created, Unauthorized, IncompleteProfile, InvalidCatalog, Conflict }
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
