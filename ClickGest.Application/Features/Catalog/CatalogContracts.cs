using ClickGest.Shared.Inventory;

namespace ClickGest.Application.Features.Catalog;

public sealed record CategoryRow(Guid Id, string Name, bool IsActive, long Version);
public sealed record ProductRow(Guid Id, string Name, string? Sku, Guid? CategoryId, string? CategoryName,
    string? UnitCode, decimal BasePrice, decimal? TaxPercentage, bool IsActive, long Version);
public sealed record CatalogPage(ProductRow[] Products, CategoryRow[] Categories, int Total, int Used, int? Limit);
public sealed record CategoryInput(string? Name, bool IsActive = true, long Version = 0);
public sealed record ProductInput(string? Name, string? Sku, Guid? CategoryId, string? UnitCode, decimal BasePrice,
    decimal? TaxPercentage, bool IsActive = true, long Version = 0);
public sealed record CatalogStateInput(bool IsActive, long Version);
public sealed record PresentationRow(Guid Id, string Name, string UnitCode, decimal BaseQuantity, decimal Price,
    string? Barcode, bool IsActive, long Version);
public sealed record PresentationPage(Guid ProductId, string ProductName, string? BaseUnit, bool ProductActive, PresentationRow[] Presentations);
public sealed record PresentationInput(string? Name, string? UnitCode, decimal BaseQuantity, decimal Price, string? Barcode,
    bool IsActive = true, long Version = 0);
public enum CatalogIssue { None, NotFound, Conflict, Duplicate, InvalidCategory, CategoryInUse, Capacity, Unavailable, Invalid, InvalidPresentation, ProductInactive, PresentationLimit, UnitInUse }
public sealed record CatalogResult(CatalogIssue Issue, Guid? Id = null);

public static class CatalogValidation
{
    public static readonly IReadOnlyList<(string Code,string Label)> UnitOptions = StockQuantity.Units;
    public static readonly IReadOnlyList<string> Units=UnitOptions.Select(x=>x.Code).ToArray();
    public static string? ImportUnit(string? value)=>UnitOptions.FirstOrDefault(x=>
        string.Equals(x.Code,value,StringComparison.OrdinalIgnoreCase)||string.Equals(x.Label,value,StringComparison.OrdinalIgnoreCase)).Code??value;
    public static bool Presentation(PresentationInput input) =>
        ClickGest.Domain.Catalog.ProductPresentation.ValidDefinition(input.Name,input.UnitCode,input.BaseQuantity,input.Price,input.Barcode);
    public static bool Category(CategoryInput input) => ClickGest.Domain.Catalog.CategoryRules.ValidName(input.Name);
    public static bool Product(ProductInput input) =>
        ClickGest.Domain.Catalog.Product.ValidDefinition(input.Name,input.Sku,input.CategoryId,input.UnitCode,input.BasePrice,input.TaxPercentage);
}

public sealed record CatalogExportPreview(ProductRow[] Products,CategoryRow[] Categories,int Total,int Active,int Uncategorized,int Matching,string Hash)
{
    public const int Limit=5000;
    public bool TooMany=>Matching>Limit;
}
public sealed record CatalogExportRequest(string? Search,string? State,string? Category,string? Format,string? PreviewHash,Guid[]? Ids);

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
