using ClickGest.Application.Common;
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
    public static string DocumentLabel(DocumentType type,IReadOnlyList<DocumentType> types)
    {
        if(string.IsNullOrWhiteSpace(type.Description))return type.Id;
        var label=type.Description.Trim();
        return types.Any(x=>x.Id!=type.Id&&(string.Equals(x.Description?.Trim(),label,StringComparison.OrdinalIgnoreCase)||
            string.Equals(x.Id,label,StringComparison.OrdinalIgnoreCase)))?$"{label} ({type.Id})":label;
    }
    public static PartyImportPreview Parse(string? csv,IReadOnlyList<DocumentType>? documentTypes=null)
    {
        if(string.IsNullOrWhiteSpace(csv)||Encoding.UTF8.GetByteCount(csv)>CatalogCsv.MaxBytes)return new("",[],["El archivo está vacío o supera 512 KB."]);
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv)));
        var rows=new List<PartyImportLine>();var errors=new List<string>();
        var seen=new HashSet<(string?,string)>();
        try
        {
            using var parser=ImportCsvDialect.Open(csv,Header,out var lineOffset);
            if(parser is null)return new(hash,[],["Usa la plantilla con las columnas en orden."]);
            while(!parser.EndOfData)
            {
                if(rows.Count>=CatalogCsv.MaxRows){errors.Add("Máximo 500 fichas por importación.");break;}
                int line=(int)parser.LineNumber+lineOffset;var f=parser.ReadFields();
                if(f is null||f.Length!=8){rows.Add(new(line,null,["Se requieren ocho columnas."]));continue;}
                string? Clean(string value)=>string.IsNullOrWhiteSpace(value)?null:value.Trim();
                bool activeOk=ImportCsvDialect.TryState(f[7],out var active);
                var documentType=Clean(f[1]);
                bool unknownDocument=false;
                if(documentType is not null&&documentTypes is not null)
                {
                    var match=documentTypes.FirstOrDefault(x=>string.Equals(x.Id,documentType,StringComparison.OrdinalIgnoreCase))??
                        documentTypes.FirstOrDefault(x=>string.Equals(DocumentLabel(x,documentTypes),documentType,StringComparison.OrdinalIgnoreCase));
                    if(match is null)unknownDocument=true;else documentType=match.Id;
                }
                var input=new PartyInput(Clean(f[0]),documentType,Clean(f[2]),Clean(f[3]),Clean(f[4]),Clean(f[5]),Clean(f[6]),active);
                var issues=new List<string>();
                if(unknownDocument)issues.Add("Tipo de documento no disponible. Descarga una plantilla actualizada.");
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
