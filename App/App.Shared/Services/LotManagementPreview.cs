using App.Shared.Models.Operations;

namespace App.Shared.Services;

/// <summary>Snapshot-only preview. PostgreSQL revalidates the operation when submitted.</summary>
public static class LotManagementPreview
{
    private const decimal MaximumDelta=1_000_000_000m;
    // Management.stock_lots.on_hand is numeric(24,6).
    private const decimal MaximumStock=999_999_999_999_999_999.999999m;
    public sealed record Adjustment(decimal? Delta,decimal? OnHandAfter,decimal? AvailableAfter,string? Error)
    {
        public bool Valid=>Delta.HasValue&&OnHandAfter.HasValue&&AvailableAfter.HasValue&&Error is null;
    }
    private static Adjustment Invalid(string error)=>new(null,null,null,error);
    public static bool ValidReason(string? reason)=>!string.IsNullOrWhiteSpace(reason)&&reason.Trim().Length<=250&&!reason.Contains('\0');
    public static bool CanChangeBlock(StockLot lot)=>lot.Blocked||lot.Reserved==0;
    public static decimal AvailableFor(StockLot lot,decimal onHand,bool blocked)=>
        !blocked&&!lot.IsExpired&&lot.ProductActive&&lot.ControlComplete?Math.Max(0m,onHand-lot.Reserved):0m;
    public static Adjustment Evaluate(StockLot lot,bool? increase,decimal? quantity)
    {
        if(!increase.HasValue)return Invalid("Selecciona Entrada o Salida.");
        if(quantity is not decimal q||q<=0||q>MaximumDelta||decimal.Round(q,6)!=q)
            return Invalid("Introduce una cantidad positiva de hasta seis decimales (máximo 1.000.000.000).");
        var delta=increase.Value?q:-q;
        var onHand=lot.OnHand+delta;
        if(onHand<lot.Reserved)return Invalid("La salida superaría las existencias físicas sin reservar.");
        if(onHand>MaximumStock)return Invalid("La existencia resultante excede la capacidad admitida.");
        return new(delta,onHand,AvailableFor(lot,onHand,lot.Blocked),null);
    }
}
