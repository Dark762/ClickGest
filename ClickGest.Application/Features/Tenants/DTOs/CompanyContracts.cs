namespace ClickGest.Application.Features.Accounts;

public sealed record MyCompany(Guid Id, string Name, string Role, bool Available, string? CountryId,
    Guid? BillingAccountId, string? PlanName, int? MaxTenants, int? UsedTenants);

public sealed record CompanyCreation(Guid? Id, string Code);

public sealed record CompanyDetails(Guid Id,string Name,string? LegalName,string? Address,string? PostalCode,string? DocumentNumber,string? CountryId,string? DocumentTypeId);

public sealed record CompanyDetailsUpdate(string Name,string? LegalName,string? Address,string? PostalCode);
