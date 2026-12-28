using ClickGest.Application.Features.Catalog;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace ClickGest.Application.Features.Parties;
public sealed record PartyImportRequest(string? Csv,Guid? ConfirmationId=null,string? PreviewHash=null);
public sealed record PartyImportLine(int Row,PartyInput? Input,string[] Errors);
public sealed record PartyImportPreview(string Hash,PartyImportLine[] Rows,string[] Errors)
{
    public bool CanConfirm=>Rows.Length>0&&Errors.Length==0&&Rows.All(x=>x.Input is not null&&x.Errors.Length==0);
}
public sealed record PartyImportResult(PartyImportPreview Preview,int Created,bool Replayed=false);
public static class PartyCsv
{
    public const string Header="Nombre;TipoDocumento;Documento;Contacto;Correo;Telefono;Direccion;Activo";
    public static PartyImportPreview Parse(string? csv)
    {
        if(string.IsNullOrWhiteSpace(csv)||Encoding.UTF8.GetByteCount(csv)>CatalogCsv.MaxBytes)return new("",[],["El archivo está vacío o supera 512 KB."]);
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv)));
        var rows=new List<PartyImportLine>();var errors=new List<string>();
        var seen=new HashSet<(string?,string)>();
        try
        {
            using var parser=new TextFieldParser(new StringReader(csv.TrimStart('\uFEFF')));
            parser.SetDelimiters(";");parser.HasFieldsEnclosedInQuotes=true;parser.TrimWhiteSpace=false;
            if(parser.ReadFields() is not { } header||!header.SequenceEqual(Header.Split(';'),StringComparer.OrdinalIgnoreCase))return new(hash,[],["Usa la plantilla con las ocho columnas en orden."]);
            while(!parser.EndOfData)
            {
                if(rows.Count>=CatalogCsv.MaxRows){errors.Add("Máximo 500 fichas por importación.");break;}
                int line=(int)parser.LineNumber;var f=parser.ReadFields();
                if(f is null||f.Length!=8){rows.Add(new(line,null,["Se requieren ocho columnas."]));continue;}
                string? Clean(string value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
                bool activeOk=bool.TryParse(f[7].Trim(),out var active);
                var input=new PartyInput(Clean(f[0]),Clean(f[1]),Clean(f[2]),Clean(f[3]),Clean(f[4]),Clean(f[5]),Clean(f[6]),active);
                var issues=new List<string>();
                if(!activeOk||!PartyValidation.IsValid(input)||f.Any(x=>x.Contains('\0')))issues.Add("Revisa nombre, documento, correo, longitud y estado.");
                if(input.TaxId is not null&&!seen.Add((input.DocumentTypeId,input.TaxId.ToUpperInvariant())))issues.Add("Documento repetido en el archivo.");
                rows.Add(new(line,input,issues.ToArray()));
            }
        }
        catch(MalformedLineException){errors.Add("CSV mal formado; revisa delimitadores y comillas.");}
        if(rows.Count==0)errors.Add("No hay fichas para importar.");
        return new(hash,rows.ToArray(),errors.ToArray());
    }
}
