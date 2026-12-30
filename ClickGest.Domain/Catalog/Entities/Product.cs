using ClickGest.Domain.Common;
using ClickGest.Shared.Inventory;

namespace ClickGest.Domain.Catalog;

/// <summary>Current product snapshot used by commercial operations; historical document lines remain separate.</summary>
public sealed record Product(Guid Id,string Name,string? Sku,string? CategoryName,string? UnitCode,
    decimal Price,decimal? TaxRate,bool IsActive,bool RequiresLot,bool RequiresExpiry)
{
    public bool CanReceive=>IsActive&&!string.IsNullOrEmpty(UnitCode);
    public bool CanDraft=>IsActive&&!string.IsNullOrWhiteSpace(UnitCode);
    public bool CanSell=>CanDraft&&TaxRate is decimal tax&&CommercialRules.Percent(tax);

    public static bool ValidDefinition(string? name,string? sku,Guid? categoryId,string? unit,decimal price,decimal? tax)=>
        !string.IsNullOrWhiteSpace(name)&&name.Trim().Length<=200&&(sku?.Trim().Length??0)<=50&&
        StockQuantity.Precision(unit).HasValue&&price>=0&&price<=9999999999999999.99m&&decimal.Round(price,2)==price&&
        tax is decimal rate&&CommercialRules.Percent(rate)&&categoryId!=Guid.Empty;
}
