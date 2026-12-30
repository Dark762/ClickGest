using ClickGest.Shared.Inventory;

namespace ClickGest.Application.Features.Catalog;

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
