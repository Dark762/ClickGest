namespace ClickGest.Application.Features.Accounts;

public sealed record MyCompany(Guid Id, string Name, string Role, bool Available, string? CountryId,
    Guid? BillingAccountId, string? PlanName, int? MaxTenants, int? UsedTenants);
public sealed record MySession(Guid Id, DateTime CreatedAt, DateTime ExpiresAt, bool Current, string? ClientPlatform, string? ClientOs, string? ClientBrowser, DateTime? StartedAt);
public sealed record ChangeMyPassword(string CurrentPassword, string NewPassword);
public sealed record CompanyCreation(Guid? Id, string Code);
public sealed record CompanyDetails(Guid Id,string Name,string? LegalName,string? Address,string? PostalCode,string? DocumentNumber,string? CountryId,string? DocumentTypeId);
public sealed record CompanyDetailsUpdate(string Name,string? LegalName,string? Address,string? PostalCode);
public interface IMyAccountStore
{
    Task<bool> UpdateNameAsync(Guid userId, string name);
    Task<bool> ChangePasswordAsync(Guid userId, ChangeMyPassword request);
    Task<MySession[]> GetSessionsAsync(Guid userId, Guid current);
    Task<int> RevokeOtherSessionsAsync(Guid userId, Guid current);
    Task<bool> RevokeSessionAsync(Guid userId, Guid id);
    Task<CompanyDetails?> GetCompanyAsync(Guid userId,Guid tenantId);
    Task<bool> UpdateCompanyAsync(Guid userId,Guid tenantId,CompanyDetailsUpdate request);
    Task<MyCompany[]> GetCompaniesAsync(Guid userId);
    Task<CompanyCreation> CreateCompanyAsync(Guid userId, Guid currentTenant, BusinessSetup request);
}
