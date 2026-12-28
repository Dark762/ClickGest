using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace ClickGest.Application.Features.Catalog;

public sealed record CatalogImportRequest(string? Csv,Guid? ConfirmationId=null,string? PreviewHash=null);
public sealed record CatalogImportLine(int Row,string? Name,string? Sku,string? Category,string? UnitCode,decimal? Price,decimal? Tax,bool IsActive,string[] Errors);
public sealed record CatalogImportPreview(string Hash,CatalogImportLine[] Rows,string[] Errors)
{
    public bool CanConfirm => Rows.Length>0 && Errors.Length==0 && Rows.All(x=>x.Errors.Length==0);
}
public sealed record CatalogImportResult(CatalogImportPreview Preview,int Created,bool Replayed=false);
public static class CatalogCsv
{
    public const int MaxRows=500,MaxBytes=512*1024;
    public const string Header="Nombre;SKU;Categoria;Unidad;Precio;Impuesto;Activo";
    public static CatalogImportPreview Parse(string? csv)
    {
        if(string.IsNullOrWhiteSpace(csv)||Encoding.UTF8.GetByteCount(csv)>MaxBytes)return new("",[],["El archivo está vacío o supera 512 KB."]);
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv)));
        var rows=new List<CatalogImportLine>();
        var errors=new List<string>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var parser=new TextFieldParser(new StringReader(csv.TrimStart('\uFEFF')));
            parser.SetDelimiters(";");parser.HasFieldsEnclosedInQuotes=true;parser.TrimWhiteSpace=false;
            var header=parser.ReadFields();
            if(header is null||!header.SequenceEqual(Header.Split(';'),StringComparer.OrdinalIgnoreCase))return new(hash,[],["Usa la plantilla con las siete columnas en orden."]);
            while(!parser.EndOfData)
            {
                if(rows.Count>=MaxRows){errors.Add("Máximo 500 productos por importación.");break;}
                int line=(int)parser.LineNumber;
                var fields=parser.ReadFields();
                if(fields is null||fields.Length!=7){rows.Add(new(line,null,null,null,null,null,null,true,["Se requieren siete columnas."]));continue;}
                string? Clean(string value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
                var name=Clean(fields[0]);var sku=Clean(fields[1]);var cat=Clean(fields[2]);var unit=Clean(fields[3]);
                var rowErrors=new List<string>();
                bool priceOk=TryDecimal(fields[4],out var price);
                bool taxOk=TryDecimal(fields[5],out var tax);
                bool activeOk=bool.TryParse(fields[6].Trim(),out var active);
                if(!priceOk||!taxOk||!activeOk||!CatalogValidation.Product(new(name,sku,null,unit,price,tax,active))||(cat?.Length??0)>100)
                    rowErrors.Add("Nombre, unidad, precio, impuesto o estado no válido.");
                if(sku is not null&&!seen.Add(sku))rowErrors.Add("SKU repetido en el archivo.");
                if(fields.Any(f=>f.Contains('\0')))rowErrors.Add("Carácter no válido.");
                rows.Add(new(line,name,sku,cat,unit,priceOk?price:null,taxOk?tax:null,active,rowErrors.ToArray()));
            }
        }
        catch(MalformedLineException){errors.Add("CSV mal formado; revisa delimitadores y comillas.");}
        if(rows.Count==0)errors.Add("No hay productos para importar.");
        return new(hash,rows.ToArray(),errors.ToArray());
    }
    private static bool TryDecimal(string value,out decimal number)=>decimal.TryParse(value.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out number);
    public static string Cell(string? value)
    {
        var s=value??"";
        var first=s.TrimStart();
        // Spreadsheet formula injection. The leading apostrophe is an intentional export escape.
        if(first.Length>0&&"=+-@".Contains(first[0])||s.StartsWith('\t')||s.StartsWith('\r')||s.StartsWith('\n'))s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    public static string Export(IEnumerable<ProductRow> products)
    {
        var output=new StringBuilder(Header+"\r\n");
        foreach(var p in products)output.AppendLine(string.Join(';',Cell(p.Name),Cell(p.Sku),Cell(p.CategoryName),Cell(p.UnitCode),
            p.BasePrice.ToString(CultureInfo.InvariantCulture),p.TaxPercentage?.ToString(CultureInfo.InvariantCulture)??"",p.IsActive?"true":"false"));
        return output.ToString();
    }
}
