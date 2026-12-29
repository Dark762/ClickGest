namespace App.Shared.Services;

/// <summary>Non-authoritative UI preview; the API still validates and converts every receipt.</summary>
public static class ReceiptQuantityPreview
{
    public static decimal? Calculate(decimal? quantity,string? unit,decimal factor,bool presentation)=>
        StockQuantity.Convert(quantity,unit,factor,presentation);
}
