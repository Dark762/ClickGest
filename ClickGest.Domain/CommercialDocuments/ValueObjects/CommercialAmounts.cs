namespace ClickGest.Domain.CommercialDocuments;

/// <summary>Non-fiscal amounts, using the existing cumulative rounding rule for partial deliveries.</summary>
public readonly record struct CommercialAmounts(decimal Net,decimal Tax,decimal Surcharge)
{
    public decimal Total=>Net+Tax+Surcharge;
    public static decimal RoundMoney(decimal amount)=>Math.Round(amount,2,MidpointRounding.AwayFromZero);
    public static CommercialAmounts ForQuantity(decimal quantity,decimal price,decimal discount,decimal taxRate,decimal surchargeRate)
    {
        var net=RoundMoney(price*quantity*(1-discount/100));
        return new(net,RoundMoney(net*taxRate/100),RoundMoney(net*surchargeRate/100));
    }
    public static CommercialAmounts ForDelivery(decimal alreadyDelivered,decimal requested,decimal price,decimal discount,decimal taxRate,decimal surchargeRate)
    {
        var previous=ForQuantity(alreadyDelivered,price,discount,taxRate,surchargeRate);
        var next=ForQuantity(alreadyDelivered+requested,price,discount,taxRate,surchargeRate);
        return new(next.Net-previous.Net,next.Tax-previous.Tax,next.Surcharge-previous.Surcharge);
    }
    public CommercialAmounts Reverse()=>new(-Net,-Tax,-Surcharge);
}
