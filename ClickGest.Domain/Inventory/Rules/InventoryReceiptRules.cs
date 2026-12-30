using ClickGest.Domain.Common;
using ClickGest.Shared.Inventory;

namespace ClickGest.Domain.Inventory;

public static class InventoryReceiptRules
{
    public static bool ValidLine(decimal quantity,string? lotCode)=>CommercialRules.Quantity(quantity)&&CommercialRules.Optional(lotCode,100);
    public static string? LotError(string code,DateOnly? expiresOn,bool requiresLot,bool requiresExpiry,DateOnly date)
    {
        if(requiresLot&&code.Length==0)return "Introduce el código de lote obligatorio del producto.";
        if(requiresExpiry&&!expiresOn.HasValue)return "Introduce la fecha de caducidad obligatoria del producto.";
        if(expiresOn.HasValue&&expiresOn.Value<=date)return "No se admite recepción de mercancía caducada.";
        return null;
    }
    public static bool ValidMinimum(decimal minimum,string? unit)=>minimum>=0&&minimum<=StockQuantity.Maximum&&(minimum==0||StockQuantity.Exact(minimum,unit));
    public static bool ValidAdjustment(decimal quantity,string? reason)=>quantity>=-StockQuantity.Maximum&&quantity<=StockQuantity.Maximum&&quantity!=0&&CommercialRules.Text(reason,250);
    public static bool CanEdit(int? currentVersion,string? currentStatus,int expectedVersion)=>
        currentVersion is null?expectedVersion==0:currentVersion==expectedVersion&&currentStatus=="DRAFT";
    public static bool CanConfirm(Guid? supplierId,int lines)=>supplierId.HasValue&&lines>0;
}
