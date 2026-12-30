namespace ClickGest.Application.Features.Catalog;

public sealed record CatalogExportPreview(ProductRow[] Products,CategoryRow[] Categories,int Total,int Active,int Uncategorized,int Matching,string Hash)
{
    public const int Limit=5000;
    public bool TooMany=>Matching>Limit;
}

public sealed record CatalogExportRequest(string? Search,string? State,string? Category,string? Format,string? PreviewHash,Guid[]? Ids);
