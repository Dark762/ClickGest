namespace ClickGest.Application.Features.Parties;

public enum PartyKind { Clients, Suppliers }

public sealed record PartyInput(string? Name,string? DocumentTypeId,string? TaxId,string? ContactName,string? Email,string? Phone,string? Address,bool IsActive=true,long Version=0);

public sealed record PartyRow(Guid Id,string Name,string? DocumentTypeId,string? TaxId,string? ContactName,string? Email,string? Phone,string? Address,bool IsActive,long Version);

public sealed record DocumentType(string Id,string Description);

public sealed record PartyPage(PartyRow[] Rows,DocumentType[] DocumentTypes,int Total);

public enum PartyIssue { None, Invalid, Duplicate, NotFound, Conflict, Unavailable }

public sealed record PartyResult(PartyIssue Issue,Guid? Id=null);
