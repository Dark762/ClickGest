using ClickGest.Application.Features.Catalog;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ClickGest.Application.Common;

public sealed record ImportWorkbookRequest(byte[]? Workbook);

// Minimal, bounded OOXML support for a data sheet and an optional hidden list sheet. No package
// extraction, external relationship resolution, formulas, or Office runtime.
public static class ImportWorkbook
{
    public const int MaxBytes=512*1024,MaxRows=500;
    public const string Mime="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const int MaxExpanded=4*1024*1024;
    private static readonly XNamespace S="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace R="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace P="http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace C="http://schemas.openxmlformats.org/package/2006/content-types";

    public static byte[] Template(string header,bool product,IEnumerable<string>? referenceValues=null)
    {
        var fields=header.Split(';');
        var references=(referenceValues??[]).Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var lists=new List<(string Name,string Range,string[] Values)>();
        if(product)
        {
            lists.Add(("CG_Categorias","C2:C501",references));
            lists.Add(("CG_Unidades","D2:D501",CatalogValidation.UnitOptions.Select(x=>x.Label).ToArray()));
        }
        else lists.Add(("CG_Documentos","B2:B501",references));
        lists.Add(("CG_Estados",$"{(char)('A'+fields.Length-1)}2:{(char)('A'+fields.Length-1)}501",["Sí","No"]));
        using var buffer=new MemoryStream();
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            void Write(string path,XElement xml)
            {
                using var output=zip.CreateEntry(path).Open();xml.Save(output);
            }
            Write("[Content_Types].xml",new XElement(C+"Types",
                new XElement(C+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(C+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),
                new XElement(C+"Override",new XAttribute("PartName","/xl/workbook.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                new XElement(C+"Override",new XAttribute("PartName","/xl/worksheets/sheet1.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")),
                new XElement(C+"Override",new XAttribute("PartName","/xl/worksheets/sheet2.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")),
                new XElement(C+"Override",new XAttribute("PartName","/xl/styles.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"))));
            XElement Rel(string id,string type,string target)=>new(P+"Relationship",new XAttribute("Id",id),new XAttribute("Type",R.NamespaceName+"/"+type),new XAttribute("Target",target));
            Write("_rels/.rels",new XElement(P+"Relationships",Rel("rId1","officeDocument","xl/workbook.xml")));
            Write("xl/_rels/workbook.xml.rels",new XElement(P+"Relationships",Rel("rId1","worksheet","worksheets/sheet1.xml"),Rel("rId2","styles","styles.xml"),Rel("rId3","worksheet","worksheets/sheet2.xml")));
            Write("xl/workbook.xml",new XElement(S+"workbook",new XAttribute(XNamespace.Xmlns+"r",R.NamespaceName),
                new XElement(S+"bookViews",new XElement(S+"workbookView")),
                new XElement(S+"sheets",
                    new XElement(S+"sheet",new XAttribute("name","Datos"),new XAttribute("sheetId",1),new XAttribute(R+"id","rId1")),
                    new XElement(S+"sheet",new XAttribute("name","Listas"),new XAttribute("sheetId",2),new XAttribute("state","hidden"),new XAttribute(R+"id","rId3"))),
                new XElement(S+"definedNames",lists.Select((list,i)=>new XElement(S+"definedName",new XAttribute("name",list.Name),
                    $"'Listas'!${(char)('A'+i)}$1:${(char)('A'+i)}${Math.Max(1,list.Values.Length)}")))));
            Write("xl/styles.xml",Styles());
            var cols=new XElement(S+"cols",fields.Select((name,i)=>new XElement(S+"col",
                new XAttribute("min",i+1),new XAttribute("max",i+1),
                new XAttribute("width",name=="Nombre"||name=="Direccion"||name=="TipoDocumento"||name=="Categoria"?32:name=="Correo"?29:17),
                new XAttribute("customWidth",1),
                new XAttribute("style",product&&(name=="Precio"||name=="Impuesto")?0:1))));
            XElement ListCell(string address,string value)=>new(S+"c",new XAttribute("r",address),new XAttribute("t","inlineStr"),
                new XElement(S+"is",new XElement(S+"t",new XAttribute(XNamespace.Xml+"space","preserve"),value)));
            var listRows=Enumerable.Range(0,lists.Max(x=>x.Values.Length)).Select(i=>new XElement(S+"row",new XAttribute("r",i+1),
                lists.Select((list,j)=>i<list.Values.Length?ListCell($"{(char)('A'+j)}{i+1}",list.Values[i]):null)));
            Write("xl/worksheets/sheet2.xml",new XElement(S+"worksheet",new XElement(S+"sheetData",listRows)));
            var row=new XElement(S+"row",new XAttribute("r",1),new XAttribute("ht",23),new XAttribute("customHeight",1),
                fields.Select((name,i)=>new XElement(S+"c",new XAttribute("r",$"{(char)('A'+i)}1"),new XAttribute("t","inlineStr"),new XAttribute("s",2),
                    new XElement(S+"is",new XElement(S+"t",name)))));
            var validation=new XElement(S+"dataValidations",new XAttribute("count",lists.Count),
                lists.Select(list=>new XElement(S+"dataValidation",new XAttribute("type","list"),new XAttribute("allowBlank",1),
                    new XAttribute("showErrorMessage",1),new XAttribute("errorStyle","stop"),new XAttribute("errorTitle","Valor no disponible"),
                    new XAttribute("error","Selecciona un valor de la lista."),new XAttribute("sqref",list.Range),new XElement(S+"formula1",list.Name))));
            Write("xl/worksheets/sheet1.xml",new XElement(S+"worksheet",
                new XElement(S+"sheetViews",new XElement(S+"sheetView",new XAttribute("workbookViewId",0),
                    new XElement(S+"pane",new XAttribute("ySplit",1),new XAttribute("topLeftCell","A2"),new XAttribute("activePane","bottomLeft"),new XAttribute("state","frozen")))),
                cols,new XElement(S+"sheetData",row),validation));
        }
        return buffer.ToArray();
    }

    private static XElement Styles()=>XElement.Parse("""
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
          <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><color rgb="FFFFFFFF"/><sz val="11"/><name val="Calibri"/></font></fonts>
          <fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF4338CA"/><bgColor indexed="64"/></patternFill></fill></fills>
          <borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>
          <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
          <cellXfs count="3"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/></cellXfs>
          <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
        </styleSheet>
        """);

    // Report cells are either explicit inline text or numbers, never formulas.
    public static byte[] Report(string header,IEnumerable<object?[]> data)
    {
        var fields=header.Split(';');
        using var buffer=new MemoryStream();
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            void Write(string path,XElement xml){using var output=zip.CreateEntry(path).Open();xml.Save(output);}
            XElement Override(string path,string content)=>new(C+"Override",new XAttribute("PartName",path),new XAttribute("ContentType",content));
            Write("[Content_Types].xml",new XElement(C+"Types",
                new XElement(C+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(C+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),
                Override("/xl/workbook.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
                Override("/xl/worksheets/sheet1.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"),
                Override("/xl/styles.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")));
            XElement Rel(string id,string type,string target)=>new(P+"Relationship",new XAttribute("Id",id),new XAttribute("Type",R.NamespaceName+"/"+type),new XAttribute("Target",target));
            Write("_rels/.rels",new XElement(P+"Relationships",Rel("rId1","officeDocument","xl/workbook.xml")));
            Write("xl/_rels/workbook.xml.rels",new XElement(P+"Relationships",Rel("rId1","worksheet","worksheets/sheet1.xml"),Rel("rId2","styles","styles.xml")));
            Write("xl/workbook.xml",new XElement(S+"workbook",new XAttribute(XNamespace.Xmlns+"r",R.NamespaceName),
                new XElement(S+"bookViews",new XElement(S+"workbookView")),
                new XElement(S+"sheets",new XElement(S+"sheet",new XAttribute("name","Catálogo"),new XAttribute("sheetId",1),new XAttribute(R+"id","rId1")))));
            var styles=Styles();
            var xfs=styles.Element(S+"cellXfs")!;
            xfs.SetAttributeValue("count",4);
            xfs.Add(new XElement(S+"xf",new XAttribute("numFmtId",2),new XAttribute("fontId",0),new XAttribute("fillId",0),new XAttribute("borderId",0),new XAttribute("xfId",0),new XAttribute("applyNumberFormat",1)));
            Write("xl/styles.xml",styles);
            XElement TextCell(string address,string value,int style)=>new(S+"c",new XAttribute("r",address),new XAttribute("t","inlineStr"),new XAttribute("s",style),
                new XElement(S+"is",new XElement(S+"t",new XAttribute(XNamespace.Xml+"space","preserve"),value)));
            var rows=new XElement(S+"sheetData",new XElement(S+"row",new XAttribute("r",1),new XAttribute("ht",23),new XAttribute("customHeight",1),
                fields.Select((x,i)=>TextCell($"{(char)('A'+i)}1",x,2))));
            int r=1;
            foreach(var values in data)
            {
                r++;
                if(values.Length!=fields.Length||r>5001)throw new InvalidDataException("El informe supera el límite permitido.");
                rows.Add(new XElement(S+"row",new XAttribute("r",r),values.Select((x,i)=>{
                    var address=$"{(char)('A'+i)}{r}";
                    return x is decimal n?new XElement(S+"c",new XAttribute("r",address),new XAttribute("t","n"),new XAttribute("s",3),
                        new XElement(S+"v",n.ToString(CultureInfo.InvariantCulture))):TextCell(address,x as string??"",1);
                })));
            }
            var cols=new XElement(S+"cols",fields.Select((name,i)=>new XElement(S+"col",new XAttribute("min",i+1),new XAttribute("max",i+1),
                new XAttribute("width",name=="Nombre"?36:name=="Categoria"?25:Math.Max(17,name.Length+3)),new XAttribute("customWidth",1))));
            Write("xl/worksheets/sheet1.xml",new XElement(S+"worksheet",
                new XElement(S+"sheetViews",new XElement(S+"sheetView",new XAttribute("workbookViewId",0),
                    new XElement(S+"pane",new XAttribute("ySplit",1),new XAttribute("topLeftCell","A2"),new XAttribute("activePane","bottomLeft"),new XAttribute("state","frozen")))),
                cols,rows,new XElement(S+"autoFilter",new XAttribute("ref",$"A1:{(char)('A'+fields.Length-1)}{r}"))));
        }
        return buffer.ToArray();
    }

    public static string ToCsv(byte[]? payload,string header)
    {
        if(payload is null||payload.Length==0||payload.Length>MaxBytes)throw new InvalidDataException("El archivo Excel está vacío o supera 512 KB.");
        try
        {
            using var stream=new MemoryStream(payload,false);
            using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
            if(zip.Entries.Count>64||zip.Entries.Any(e=>e.Length>MaxExpanded)||zip.Entries.Sum(e=>e.Length)>MaxExpanded||
                zip.Entries.Select(e=>e.FullName).Distinct(StringComparer.Ordinal).Count()!=zip.Entries.Count)
                throw Invalid();
            XDocument Read(string path)
            {
                var entry=zip.GetEntry(path)??throw Invalid();
                using var xml=XmlReader.Create(entry.Open(),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxExpanded,CloseInput=true});
                return XDocument.Load(xml);
            }
            var sheets=Read("xl/workbook.xml").Root?.Element(S+"sheets")?.Elements(S+"sheet").ToArray()??[];
            if(sheets.Length is <1 or >2)throw new InvalidDataException("Usa una sola hoja de datos, como en la plantilla.");
            var relations=Read("xl/_rels/workbook.xml.rels").Root?.Elements(P+"Relationship").ToArray()??[];
            bool IsSheet(XElement sheet,string file)
            {
                var id=(string?)sheet.Attribute(R+"id");
                var relation=relations.SingleOrDefault(x=>(string?)x.Attribute("Id")==id);
                var target=(string?)relation?.Attribute("Target");
                return id is not null&&relation is not null&&(string?)relation.Attribute("Type")==R.NamespaceName+"/worksheet"&&
                    (string?)relation.Attribute("TargetMode")!="External"&&(target=="worksheets/"+file||target=="/xl/worksheets/"+file);
            }
            if(!IsSheet(sheets[0],"sheet1.xml")||(string?)sheets[0].Attribute("state") is "hidden" or "veryHidden")throw Invalid();
            // The helper sheet is only a dropdown source. Never trust its values,
            // read data from it, or evaluate its named ranges during import.
            if(sheets.Length==2&&((string?)sheets[1].Attribute("name")!="Listas"||
                (string?)sheets[1].Attribute("state") is not ("hidden" or "veryHidden")||!IsSheet(sheets[1],"sheet2.xml")||
                zip.GetEntry("xl/worksheets/sheet2.xml") is null))throw Invalid();
            var strings=zip.GetEntry("xl/sharedStrings.xml") is not null?Read("xl/sharedStrings.xml").Root?.Elements(S+"si").Select(Text).ToArray()??[]:[];
            var expected=header.Split(';');
            var output=new StringBuilder();var hasHeader=false;int count=0,lastRow=0,emittedRow=0;
            foreach(var row in Read("xl/worksheets/sheet1.xml").Root?.Element(S+"sheetData")?.Elements(S+"row")??[])
            {
                if(!int.TryParse((string?)row.Attribute("r"),NumberStyles.None,CultureInfo.InvariantCulture,out var number)||number<=lastRow)throw Invalid();
                lastRow=number;
                var cells=new string[expected.Length];var used=new HashSet<int>();
                foreach(var cell in row.Elements(S+"c"))
                {
                    if(cell.Element(S+"f") is not null)throw new InvalidDataException($"Fila {number}: las fórmulas no están permitidas; pega solo valores.");
                    var value=Value(cell,strings);
                    if(value.Length==0)continue;
                    var address=(string?)cell.Attribute("r")??"";
                    if(address.Length<2||address[0]<'A'||address[0]>='A'+expected.Length||address[1..]!=number.ToString(CultureInfo.InvariantCulture))
                        throw new InvalidDataException($"Fila {number}: hay datos fuera de las columnas de la plantilla.");
                    int column=address[0]-'A';
                    if(!used.Add(column))throw Invalid();
                    cells[column]=value;
                }
                if(used.Count==0)continue;
                if(!hasHeader)
                {
                    if(number!=1||!cells.SequenceEqual(expected,StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("Conserva las columnas y cabeceras de la plantilla.");
                    hasHeader=true;
                }
                else
                {
                    if(number>MaxRows+1||++count>MaxRows)throw new InvalidDataException("La plantilla admite hasta 500 filas de datos.");
                }
                // Quote every field, including separators and newlines; no formula
                // escaping here because this is an internal import, not an export.
                if(output.Length>MaxBytes||output.Length+cells.Sum(x=>x?.Length??0)>MaxBytes)throw Invalid();
                for(int i=emittedRow+1;i<number;i++)output.Append("\r\n");
                emittedRow=number;
                output.AppendJoin(';',cells.Select(x=>"\""+(x??"").Replace("\"","\"\"")+"\"")).Append("\r\n");
            }
            if(!hasHeader)throw new InvalidDataException("La hoja no contiene las cabeceras de la plantilla.");
            var result=output.ToString();
            if(Encoding.UTF8.GetByteCount(result)>MaxBytes)throw Invalid();
            return result;
        }
        catch(XmlException){throw Invalid();}
        catch(InvalidOperationException){throw Invalid();}
        catch(ArgumentException){throw Invalid();}
        catch(InvalidDataException){throw;}
        catch(IOException){throw Invalid();}
    }
    private static string Text(XElement element)=>string.Concat(element.Descendants(S+"t").Select(x=>x.Value));
    private static string Value(XElement cell,string[] strings)
    {
        var kind=(string?)cell.Attribute("t");
        var value=cell.Element(S+"v")?.Value??"";
        if(kind!="inlineStr"&&value.Length==0)return "";
        return kind switch
        {
            "inlineStr"=>Text(cell.Element(S+"is")??new XElement(S+"is")),
            "s"=>int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int i)&&i>=0&&i<strings.Length?strings[i]:throw Invalid(),
            "b"=>value switch {"0"=>"false","1"=>"true",_=>throw Invalid()},
            "e"=>throw new InvalidDataException("La hoja incluye una celda con error. Corrige el valor y vuelve a importar."),
            null or "n" or "str"=>value,
            _=>throw Invalid()
        };
    }
    private static InvalidDataException Invalid()=>new("El Excel no es válido o no coincide con la plantilla de datos.");
}
