namespace ClickGest.Application.Features.Accounts;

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
