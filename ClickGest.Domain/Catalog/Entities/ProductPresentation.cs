using ClickGest.Shared.Inventory;

namespace ClickGest.Domain.Catalog;

public sealed record ProductPresentation(Guid Id,string Name,decimal Factor,decimal Price)
{
    public static bool ValidDefinition(string? name,string? unit,decimal factor,decimal price,string? barcode)=>
        !string.IsNullOrWhiteSpace(name)&&name.Trim().Length<=100&&StockQuantity.Precision(unit).HasValue&&
        factor>0&&factor<=999999999999.999999m&&decimal.Round(factor,6)==factor&&
        price>=0&&price<=9999999999999999.99m&&decimal.Round(price,2)==price&&(barcode?.Trim().Length??0)<=80;
}
