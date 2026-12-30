namespace ClickGest.Domain.Common;

/// <summary>Scalar limits shared by commercial commands. Unit-specific precision remains in StockQuantity.</summary>
public static class CommercialRules
{
    public static bool Quantity(decimal q)=>q>0 && q<=1_000_000_000m && decimal.Round(q,6)==q;
    public static bool Percent(decimal x)=>x>=0 && x<=100 && decimal.Round(x,2)==x;
    public static bool Amount(decimal x)=>x>0 && x<=999_999_999_999m && decimal.Round(x,2)==x;
    public static bool Text(string? x,int max)=>!string.IsNullOrWhiteSpace(x)&&x.Trim().Length<=max&&!x.Contains('\0');
    public static bool Optional(string? x,int max)=>string.IsNullOrWhiteSpace(x)||Text(x,max);
    public static bool LineAmount(decimal quantity,decimal price)=>price>=0&&quantity*price<=999_999_999_999m;
}
