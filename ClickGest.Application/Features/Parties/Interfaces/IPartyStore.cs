namespace ClickGest.Application.Features.Parties;

public interface IPartyStore
{
    Task<PartyPage> ListAsync(PartyKind kind,Guid tenantId,string search,string state,int offset,int limit);
    Task<PartyImportPreview?> PreviewAsync(PartyKind kind,Guid tenantId,Guid actor,string? csv);
    Task<PartyImportResult?> ConfirmAsync(PartyKind kind,Guid tenantId,Guid actor,PartyImportRequest input);
    Task<PartyResult> SaveAsync(PartyKind kind,Guid tenantId,Guid actor,Guid? id,PartyInput input);
}
