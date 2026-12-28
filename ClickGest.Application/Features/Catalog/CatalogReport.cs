using ClickGest.Application.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ClickGest.Application.Features.Catalog;

// Commercial catalog report, separate from the import template/legacy CSV.
public static class CatalogReport
{
    public const string Header="Nombre;SKU;Categoria;Unidad;Precio base;Impuesto (%);Precio con impuestos;Estado";
    public static string Hash(ProductRow[] products)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(products)));
    public static decimal? PriceWithTax(ProductRow p)=>p.TaxPercentage is decimal tax?
        decimal.Round(p.BasePrice*(1+tax/100),2,MidpointRounding.AwayFromZero):null;
    private static string Unit(string? code)=>CatalogValidation.UnitOptions.FirstOrDefault(x=>x.Code==code).Label??code??"";
    private static object?[] Fields(ProductRow p)=>[p.Name,p.Sku,p.CategoryName,Unit(p.UnitCode),p.BasePrice,p.TaxPercentage,PriceWithTax(p),p.IsActive?"Activo":"Archivado"];
    public static byte[] Csv(IEnumerable<ProductRow> products)
    {
        var output=new StringBuilder("sep=;\r\n"+Header+"\r\n");
        foreach(var p in products)
            output.AppendJoin(';',Fields(p).Select(x=>x is decimal n?n.ToString(CultureInfo.GetCultureInfo("es-ES")):CatalogCsv.Cell(x as string))).Append("\r\n");
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(output.ToString())).ToArray();
    }
    public static byte[] Excel(IEnumerable<ProductRow> products)=>ImportWorkbook.Report(Header,products.Select(Fields));
}
