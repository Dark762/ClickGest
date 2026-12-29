namespace App.Shared.Services;

/// <summary>Non-authoritative UI preview; the API still validates and converts every receipt.</summary>
public static class ReceiptQuantityPreview
{
    private const decimal Maximum=1_000_000_000m;
    private static bool Valid(decimal value)=>value>0m&&value<=Maximum&&decimal.Round(value,6)==value;

    public static decimal? Calculate(decimal? quantity,decimal factor)
    {
        if(quantity is not decimal q||!Valid(q)||factor<=0m||factor>Maximum/q)return null;
        var result=q*factor;
        return Valid(result)?result:null;
    }
}
