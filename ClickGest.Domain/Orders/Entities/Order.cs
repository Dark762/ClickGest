using ClickGest.Domain.Common;

namespace ClickGest.Domain.Orders;

public sealed record Order(Guid Id,string? Status)
{
    public bool CanPrepare=>Status=="RESERVED";
    public bool CanCancel=>Status is "RESERVED" or "PREPARED" or "PARTIAL";
    public bool CanDeliver=>Status is "PREPARED" or "PARTIAL";
    public static string DeliveryState(bool hasPending)=>hasPending?"PARTIAL":"DELIVERED";
    public static bool ValidLine(decimal quantity,decimal discount,decimal surcharge,bool anonymous=false)=>
        CommercialRules.Quantity(quantity)&&CommercialRules.Percent(discount)&&CommercialRules.Percent(surcharge)&&(!anonymous||surcharge==0);
    public static bool ValidDirectSale(Guid? clientId,bool anonymous,string? reference)=>
        anonymous?!clientId.HasValue&&CommercialRules.Text(reference,150):clientId.HasValue;
}

public sealed record OrderLineProgress(Guid Id,decimal Quantity,decimal Delivered)
{
    public bool CanDeliver(decimal requested)=>CommercialRules.Quantity(requested)&&requested<=Quantity-Delivered;
}
