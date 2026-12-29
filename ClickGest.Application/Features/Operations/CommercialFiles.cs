using System.Globalization;
using ClickGest.Shared.Time;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace ClickGest.Application.Features.Operations;

public static class CommercialFiles
{
    private static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    private static string Number(decimal value)=>value.ToString("0.######",Inv);
    private static string Ref(DocumentRow d)=>$"{d.Series}-{d.Year}-{d.Number:D6}";
    private static string Safe(string? value)=>new((value??"").Where(c=>!char.IsControl(c)).ToArray());
    public static byte[] Pdf(DocumentDetails details)
    {
        var d=details.Document;
        var rows=new List<string>();
        void Add(string value)
        {
            value=Safe(value);
            if(value.Length==0){rows.Add("");return;}
            for(int i=0;i<value.Length;i+=94)rows.Add(value.Substring(i,Math.Min(94,value.Length-i)));
        }
        Add(d.OriginalId.HasValue?"DEVOLUCIÓN COMERCIAL - DOCUMENTO NO FISCAL":"ALBARÁN DE ENTREGA - DOCUMENTO COMERCIAL NO FISCAL");
        Add($"Documento: {Ref(d)}   Fecha: {BusinessTime.Format(d.IssuedAt,"dd/MM/yyyy HH:mm zzz")} (Madrid)");
        Add($"Pedido: {d.OrderId}");
        if(d.OriginalId.HasValue)Add($"Documento de origen: {d.OriginalId}");
        Add($"Emisor: {d.IssuerName} | NIF: {d.IssuerTaxId}");Add(d.IssuerAddress);
        Add($"Receptor: {d.ReceiverName} | NIF: {d.ReceiverTaxId}");Add(d.ReceiverAddress);
        Add("");Add("DETALLE");
        foreach(var l in details.Lines)
        {
            Add($"{l.Sku??"-"} | {l.ProductName}");
            Add($"{Number(l.Quantity)} {l.PresentationName??l.UnitCode} x {Number(l.Price)} EUR; dto {Number(l.Discount)}%; IVA {Number(l.TaxRate)}%; RE {Number(l.SurchargeRate)}%");
            Add($"Base {Number(l.Net)} | IVA {Number(l.Tax)} | RE {Number(l.Surcharge)} | Total {Number(l.Total)} EUR");
            foreach(var lot in details.Lots.Where(x=>x.DocumentLineId==l.Id))
                Add($"  Lote: {(lot.LotCode.Length==0?"Sin código de lote":lot.LotCode)} | Caducidad: {lot.ExpiresOn:yyyy-MM-dd} | {Number(lot.BaseQuantity)} {l.UnitCode}");
        }
        Add("");Add("DESGLOSE DE IMPUESTOS");
        foreach(var g in details.Lines.GroupBy(l=>new {l.TaxRate,l.SurchargeRate}).OrderBy(g=>g.Key.TaxRate))
            Add($"IVA {Number(g.Key.TaxRate)}% / RE {Number(g.Key.SurchargeRate)}% : Base {Number(g.Sum(x=>x.Net))} IVA {Number(g.Sum(x=>x.Tax))} RE {Number(g.Sum(x=>x.Surcharge))}");
        Add($"BASE {Number(d.Net)} EUR | IVA {Number(d.Tax)} EUR | RE {Number(d.Surcharge)} EUR");
        Add($"TOTAL DOCUMENTO: {Number(d.Total)} EUR");
        Add("No es factura fiscal ni sustituye la facturación correspondiente.");
        // Minimal PDF 1.4 with paginated WinAnsi text, escaped literals and byte-accurate xref.
        var pages=rows.Chunk(46).ToArray();
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Count {pages.Length} /Kids [{string.Join(" ",Enumerable.Range(0,pages.Length).Select(i=>$"{4+i*2} 0 R"))}] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>"};
        for(var i=0;i<pages.Length;i++)
        {
            var stream=new StringBuilder("BT /F1 9 Tf 38 800 Td 16 TL\n");
            foreach(var line in pages[i])stream.Append('(').Append(line.Replace("\\","\\\\").Replace("(","\\(").Replace(")","\\)")).Append(") Tj T*\n");
            stream.Append($"(Pagina {i+1}/{pages.Length}) Tj ET\n");
            var body=stream.ToString();
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {5+i*2} 0 R >>");
            objects.Add($"<< /Length {Encoding.Latin1.GetByteCount(body)} >>\nstream\n{body}endstream");
        }
        using var buffer=new MemoryStream();
        void Write(string value)=>buffer.Write(Encoding.Latin1.GetBytes(value));
        Write("%PDF-1.4\n%âãÏÓ\n");var offsets=new List<long>{0};
        for(var i=0;i<objects.Count;i++){offsets.Add(buffer.Position);Write($"{i+1} 0 obj\n{objects[i]}\nendobj\n");}
        var xref=buffer.Position;Write($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach(var offset in offsets.Skip(1))Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return buffer.ToArray();
    }
    public sealed record ExportFile(byte[] Bytes,string Mime,string Name);
    public static ExportFile Export(Guid tenant,ReportData report,string format)
    {
        var docMap=report.Documents.ToDictionary(d=>d.Id);
        var pay=report.Payments.ToDictionary(p=>p.DocumentId);
        var lineGroups=report.Lines.ToLookup(l=>l.DocumentId);
        var rates=report.Lines.Select(l=>l.Line.TaxRate).Concat(new decimal[]{0,4,10,21}).Distinct().Order().ToArray();
        var headers=new List<object[]>();
        headers.Add(new object[]{"Tenant","Serie","Número","Referencia","Fecha UTC","NIF Cliente","Razón social"}.Concat(rates.SelectMany(r=>new object[]{$"Base IVA {Number(r)}%",$"Cuota IVA {Number(r)}%"})).Concat(new object[]{"Base imponible","Cuota IVA","Recargo equivalencia","Total","Estado de cobro","Cobrado","Pendiente","Medios de pago","Pedido origen","Documento origen","Fecha España (Europe/Madrid)"}).ToArray());
        foreach(var d in report.Documents)
        {
            var p=pay[d.Id];var lines=lineGroups[d.Id];
            headers.Add(new object[]{tenant.ToString(),d.Series,d.Number,Ref(d),d.IssuedAt.ToString("yyyy-MM-dd HH:mm",Inv),d.ReceiverTaxId,d.ReceiverName}
              .Concat(rates.SelectMany(r=>new object[]{lines.Where(l=>l.Line.TaxRate==r).Sum(l=>l.Line.Net),lines.Where(l=>l.Line.TaxRate==r).Sum(l=>l.Line.Tax)}))
              .Concat(new object[]{d.Net,d.Tax,d.Surcharge,d.Total,p.Returned?"Devuelto":p.Pending==0?"Cobrado":p.Collected>0?"Parcial":"Pendiente",p.Collected,p.Pending,p.Methods,d.OrderId.ToString(),d.OriginalId?.ToString()??"",BusinessTime.Format(d.IssuedAt,"yyyy-MM-dd HH:mm zzz")}).ToArray());
        }
        var detail=new List<object[]>{new object[]{"Referencia","Fecha UTC","NIF Cliente","SKU","Descripción","Categoría","Cantidad","Unidad","Presentación","Cantidad base","Precio unitario","Descuento %","Base línea","IVA %","Cuota IVA","RE %","Cuota RE","Total línea","Lotes","Fecha España (Europe/Madrid)"}};
        foreach(var row in report.Lines)
        {
            var d=docMap[row.DocumentId];var l=row.Line;
            detail.Add(new object[]{Ref(d),d.IssuedAt.ToString("yyyy-MM-dd HH:mm",Inv),d.ReceiverTaxId,l.Sku??"",l.ProductName,l.CategoryName??"",l.Quantity,l.UnitCode,l.PresentationName??"",l.BaseQuantity,l.Price,l.Discount,l.Net,l.TaxRate,l.Tax,l.SurchargeRate,l.Surcharge,l.Total,row.Lots,BusinessTime.Format(d.IssuedAt,"yyyy-MM-dd HH:mm zzz")});
        }
        if(format=="headers"||format=="lines")return new(Csv(format=="headers"?headers:detail),"text/csv; charset=utf-8",$"clickgest-{format}.csv");
        return new(Workbook(headers,detail),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet","clickgest-operaciones.xlsx");
    }
    private static byte[] Csv(IEnumerable<object[]> rows)
    {
        string Cell(object value)
        {
            if(value is decimal d)return d.ToString("0.######",CultureInfo.GetCultureInfo("es-ES"));
            if(value is int i)return i.ToString(Inv);
            var s=Safe(value.ToString());if(s.TrimStart().Length>0&&"=+-@".Contains(s.TrimStart()[0]))s="'"+s;
            return "\""+s.Replace("\"","\"\"")+"\"";
        }
        var csv=string.Join("\r\n",rows.Select(r=>string.Join(";",r.Select(Cell))))+"\r\n";
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
    }
    private static byte[] Workbook(List<object[]> headers,List<object[]> lines)
    {
        XNamespace main="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        XNamespace rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        XNamespace pkg="http://schemas.openxmlformats.org/package/2006/relationships";
        XNamespace ct="http://schemas.openxmlformats.org/package/2006/content-types";
        using var buffer=new MemoryStream();
        using(var archive=new ZipArchive(buffer,ZipArchiveMode.Create,true))
        {
            void Entry(string path,XElement xml){using var stream=archive.CreateEntry(path).Open();new XDocument(xml).Save(stream);}
            Entry("[Content_Types].xml",new XElement(ct+"Types",
                new XElement(ct+"Default",new XAttribute("Extension","rels"),new XAttribute("ContentType","application/vnd.openxmlformats-package.relationships+xml")),
                new XElement(ct+"Default",new XAttribute("Extension","xml"),new XAttribute("ContentType","application/xml")),
                new XElement(ct+"Override",new XAttribute("PartName","/xl/workbook.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
                Enumerable.Range(1,2).Select(i=>new XElement(ct+"Override",new XAttribute("PartName",$"/xl/worksheets/sheet{i}.xml"),new XAttribute("ContentType","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")))));
            Entry("_rels/.rels",new XElement(pkg+"Relationships",new XElement(pkg+"Relationship",new XAttribute("Id","rId1"),new XAttribute("Type",rel.NamespaceName+"/officeDocument"),new XAttribute("Target","xl/workbook.xml"))));
            Entry("xl/workbook.xml",new XElement(main+"workbook",new XAttribute(XNamespace.Xmlns+"r",rel),new XElement(main+"sheets",
                new XElement(main+"sheet",new XAttribute("name","Cabeceras"),new XAttribute("sheetId",1),new XAttribute(rel+"id","rId1")),
                new XElement(main+"sheet",new XAttribute("name","Lineas"),new XAttribute("sheetId",2),new XAttribute(rel+"id","rId2")))));
            Entry("xl/_rels/workbook.xml.rels",new XElement(pkg+"Relationships",Enumerable.Range(1,2).Select(i=>new XElement(pkg+"Relationship",new XAttribute("Id",$"rId{i}"),new XAttribute("Type",rel.NamespaceName+"/worksheet"),new XAttribute("Target",$"worksheets/sheet{i}.xml")))));
            void Sheet(int index,List<object[]> rows)
            {
                XElement Cell(object v)
                {
                    if(v is decimal dec)return new XElement(main+"c",new XElement(main+"v",dec.ToString(Inv)));
                    if(v is int integer)return new XElement(main+"c",new XElement(main+"v",integer.ToString(Inv)));
                    return new XElement(main+"c",new XAttribute("t","inlineStr"),new XElement(main+"is",new XElement(main+"t",Safe(v.ToString()))));
                }
                var data=new XElement(main+"sheetData",rows.Select((r,i)=>new XElement(main+"row",new XAttribute("r",i+1),r.Select(Cell))));
                Entry($"xl/worksheets/sheet{index}.xml",new XElement(main+"worksheet",data));
            }
            Sheet(1,headers);Sheet(2,lines);
        }
        return buffer.ToArray();
    }
}
