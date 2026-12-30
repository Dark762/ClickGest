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
