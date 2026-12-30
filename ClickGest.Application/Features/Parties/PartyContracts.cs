using System.Net.Mail;

namespace ClickGest.Application.Features.Parties;

public enum PartyKind { Clients, Suppliers }
public sealed record PartyInput(string? Name,string? DocumentTypeId,string? TaxId,string? ContactName,string? Email,string? Phone,string? Address,bool IsActive=true,long Version=0);
public sealed record PartyRow(Guid Id,string Name,string? DocumentTypeId,string? TaxId,string? ContactName,string? Email,string? Phone,string? Address,bool IsActive,long Version);
public sealed record DocumentType(string Id,string Description);
public sealed record PartyPage(PartyRow[] Rows,DocumentType[] DocumentTypes,int Total);
public enum PartyIssue { None, Invalid, Duplicate, NotFound, Conflict, Unavailable }
public sealed record PartyResult(PartyIssue Issue,Guid? Id=null);
public static class PartyValidation
{
    public static bool IsValid(PartyInput x) => new ClickGest.Domain.Parties.PartyDetails(
        x.Name,x.DocumentTypeId,x.TaxId,x.ContactName,x.Email,x.Phone,x.Address).IsValid;
}
public interface IPartyStore
{
    Task<PartyPage> ListAsync(PartyKind kind,Guid tenantId,string search,string state,int offset,int limit);
    Task<PartyImportPreview?> PreviewAsync(PartyKind kind,Guid tenantId,Guid actor,string? csv);
    Task<PartyImportResult?> ConfirmAsync(PartyKind kind,Guid tenantId,Guid actor,PartyImportRequest input);
    Task<PartyResult> SaveAsync(PartyKind kind,Guid tenantId,Guid actor,Guid? id,PartyInput input);
}
