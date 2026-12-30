using ClickGest.Shared.Inventory;

namespace ClickGest.Domain.Inventory;

/// <summary>Snapshot of a lot under the tenant transaction; storage balances are never rounded.</summary>
public sealed record StockLot(Guid Id,string LotCode,DateTime? ExpiresOn,decimal OnHand,decimal Reserved,bool Blocked)
{
    public static bool IsUsable(DateTime? expires,bool blocked,DateTime date)=>!blocked&&(!expires.HasValue||expires.Value.Date>date);

    public bool IsEligible(bool requiresLot,bool requiresExpiry,DateTime date)=>
        IsUsable(ExpiresOn,Blocked,date)&&(!requiresLot||LotCode.Length!=0)&&(!requiresExpiry||ExpiresOn.HasValue);

    public decimal Reservable(decimal requested,string? unit,bool requiresLot,bool requiresExpiry,DateTime date)=>
        requested>0&&IsEligible(requiresLot,requiresExpiry,date)?
            Math.Min(requested,StockQuantity.Reservable(OnHand-Reserved,unit)):0;
}
