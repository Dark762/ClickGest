namespace ClickGest.Application.Features.Catalog;

public sealed record CatalogImportRequest(string? Csv,Guid? ConfirmationId=null,string? PreviewHash=null);

public sealed record CatalogImportLine(int Row,string? Name,string? Sku,string? Category,string? UnitCode,decimal? Price,decimal? Tax,bool IsActive,string[] Errors);

public sealed record CatalogImportPreview(string Hash,CatalogImportLine[] Rows,string[] Errors)
{
    public int UncategorizedCount => Rows.Count(x=>x.Errors.Length==0&&x.Category is null);
    public bool CanConfirm => Rows.Length>0 && Errors.Length==0 && Rows.All(x=>x.Errors.Length==0);
}

public sealed record CatalogImportResult(CatalogImportPreview Preview,int Created,bool Replayed=false);
