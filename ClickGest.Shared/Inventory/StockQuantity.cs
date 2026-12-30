using System.Globalization;

#if CLICKGEST_UI
namespace App.Shared.Services;
#else
namespace ClickGest.Shared.Inventory;
#endif

/// <summary>Exact commercial quantities; fixed presentations are counted in whole formats.</summary>
public static class StockQuantity
{
    public const decimal Maximum=1_000_000_000m;
    public const decimal MaximumFactor=999_999_999_999.999999m;
    private static readonly (string Code,string Label,int Decimals)[] Definitions=
    [
        ("unit","Unidad",0),("box","Caja",0),("pack","Paquete",0),("bottle","Botella",0),("pallet","Palé",0),
        ("kg","Kilogramo",3),("g","Gramo",3),("l","Litro",3),("ml","Mililitro",3),("m","Metro",3)
    ];
    public static IReadOnlyList<(string Code,string Label)> Units {get;}=Array.AsReadOnly(Definitions.Select(x=>(x.Code,x.Label)).ToArray());
    public static int? Precision(string? unit)
    {
        foreach(var definition in Definitions)if(definition.Code==unit)return definition.Decimals;
        return null;
    }
    public static string Label(string? unit)=>Units.FirstOrDefault(x=>x.Code==unit).Label??"Sin unidad definida";
    // Human-readable base quantity for operational views; does not change stock.
    public static string FormatWithUnit(decimal quantity,string? unit)
    {
        var amount=quantity.ToString("0.######",CultureInfo.GetCultureInfo("es-ES"));
        if(!Precision(unit).HasValue)return $"{amount} (unidad no definida)";
        var label=Label(unit).ToLowerInvariant();
        if(Math.Abs(quantity)==1m)return $"{amount} {label}";
        return $"{amount} {(unit=="unit"?"unidades":label+"s")}";
    }
    public static string Step(string? unit,bool presentation=false)=>!presentation&&Precision(unit)==3?"0.001":"1";
    public static string Hint(string? unit,bool presentation=false)=>presentation?"Introduce un número entero de presentaciones completas.":Precision(unit) switch
    {
        0=>"Esta unidad solo admite cantidades enteras.",
        3=>"Esta unidad admite hasta tres decimales (por ejemplo, 0,850).",
        _=>"Configura primero una unidad de medida válida."
    };
    public static bool Exact(decimal quantity,string? unit)=>Precision(unit) is int digits&&decimal.Round(quantity,digits)==quantity;
    public static bool Valid(decimal quantity,string? unit,bool presentation=false)=>
        Precision(unit).HasValue&&quantity>0&&quantity<=Maximum&&(presentation?decimal.Truncate(quantity)==quantity:Exact(quantity,unit));
    public static bool ValidFactor(decimal factor,string? unit)=>factor>0&&factor<=MaximumFactor&&Exact(factor,unit);
    public static decimal? Convert(decimal? quantity,string? unit,decimal factor,bool presentation)
    {
        if(quantity is not decimal q||!Valid(q,unit,presentation)||!ValidFactor(factor,unit)||factor>Maximum/q)return null;
        var result=q*factor;
        return Valid(result,unit)?result:null;
    }
    // A legacy fractional balance is never rounded in storage; only complete admissible increments can be newly reserved.
    public static decimal Reservable(decimal quantity,string? unit)=>Precision(unit) switch
    {
        0=>decimal.Truncate(Math.Max(0,quantity)),
        3=>decimal.Truncate(Math.Max(0,quantity)*1000m)/1000m,
        _=>0m
    };
}
