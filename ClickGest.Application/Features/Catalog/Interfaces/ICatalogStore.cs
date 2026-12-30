namespace ClickGest.Application.Features.Catalog;

public interface ICatalogStore
{
    Task<CatalogPage> ListAsync(Guid tenantId, string search, string state, int offset, int limit);
    Task<CatalogImportPreview?> PreviewImportAsync(Guid tenantId,Guid actor,string? csv);
    Task<CatalogImportResult?> ConfirmImportAsync(Guid tenantId,Guid actor,CatalogImportRequest input);
    Task<CatalogExportPreview> ExportPreviewAsync(Guid tenantId,string search,string state,Guid? categoryId,bool uncategorized);
    Task<string?> ExportAsync(Guid tenantId,string search,string state);
    Task<CatalogResult> SaveCategoryAsync(Guid tenantId, Guid actor, Guid? id, CategoryInput input);
    Task<CatalogResult> SaveProductAsync(Guid tenantId, Guid actor, Guid? id, ProductInput input);
    Task<PresentationPage?> ListPresentationsAsync(Guid tenantId, Guid productId);
    Task<CatalogResult> SavePresentationAsync(Guid tenantId, Guid actor, Guid productId, Guid? id, PresentationInput input);
    Task<CatalogResult> SetProductStateAsync(Guid tenantId, Guid actor, Guid id, CatalogStateInput input);
}
