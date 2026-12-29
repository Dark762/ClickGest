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
    public static byte[] Pdf(DocumentDetails details,DocumentLogo? logo=null)
    {
        var d=details.Document;
        var es=CultureInfo.GetCultureInfo("es-ES");
        string Money(decimal v)=>v.ToString("N2",es);
        string Qty(decimal v)=>v.ToString("0.######",es);
        // Courier has fixed character width, allowing deterministic wrapping without an external PDF service.
        IEnumerable<string> Wrap(string? value,int width)
        {
            var clean=Safe(value);
            if(clean.Length==0){yield return "";yield break;}
            while(clean.Length>width)
            {
                var cut=clean.LastIndexOf(' ',width);
                if(cut<=0)cut=width;
                yield return clean[..cut];clean=clean[cut..].TrimStart();
            }
            yield return clean;
        }
        var pages=new List<StringBuilder>();
        StringBuilder page=null!;
        int y=0;
        void Text(int x,int top,string value,int size=9,bool bold=false)
        {
            var escaped=Safe(value).Replace("\\","\\\\").Replace("(","\\(").Replace(")","\\)");
            page.Append($"BT /{(bold?"F2":"F1")} {size} Tf 1 0 0 1 {x} {top} Tm ({escaped}) Tj ET\n");
        }
        void Fill(int x,int bottom,int w,int h,string color)=>page.Append($"{color} rg {x} {bottom} {w} {h} re f 0.10 0.12 0.20 rg\n");
        void Rule(int bottom)=>page.Append($"0.82 0.84 0.89 RG 36 {bottom} m 559 {bottom} l S\n");
        void NewPage()
        {
            page=new StringBuilder();pages.Add(page);
            Fill(36,750,523,57,"0.91 0.92 0.98");
            Text(47,785,d.OriginalId.HasValue?"DEVOLUCIÓN COMERCIAL":d.Series=="VTA"?"REGISTRO INTERNO DE VENTA":"ALBARÁN DE ENTREGA",18,true);
            Text(47,767,"DOCUMENTO COMERCIAL NO FISCAL",10,true);
            if(logo is not null)
            {
                var scale=Math.Min(82d/logo.Width,46d/logo.Height);
                var w=(int)Math.Max(1,logo.Width*scale);var h=(int)Math.Max(1,logo.Height*scale);
                page.Append($"q {w} 0 0 {h} {549-w} {755+(46-h)/2} cm /Logo Do Q\n");
            }
            Text(36,733,$"Referencia: {Ref(d)}",11,true);
            Text(36,717,$"Emisión: {BusinessTime.Format(d.IssuedAt,"dd/MM/yyyy HH:mm zzz")} (Madrid)");
            Text(36,703,$"Pedido: {d.OrderId}");
            y=686;
        }
        void TableHeader()
        {
            Fill(36,y-20,523,23,"0.88 0.90 0.96");
            Text(42,y-12,"Producto / referencia",9,true);Text(218,y-12,"Cantidad",9,true);
            Text(282,y-12,"Precio",9,true);Text(357,y-12,"Dto/IVA/RE",9,true);Text(484,y-12,"Total EUR",9,true);
            y-=35;
        }
        void Ensure(int height,bool table=false)
        {
            if(y-height>=70)return;
            NewPage();if(table)TableHeader();
        }
        void Party(string label,string name,string nif,string address)
        {
            Ensure(32);Text(36,y,label,11,true);y-=15;
            foreach(var value in Wrap(name,94).Concat(Wrap("NIF: "+nif,94)).Concat(Wrap(address,94)))
            {Ensure(14);Text(36,y,value);y-=13;}
            y-=8;
        }
        NewPage();
        if(d.OriginalId.HasValue){Text(36,y,$"Documento de origen: {d.OriginalId}");y-=17;}
        Party("EMISOR",d.IssuerName,d.IssuerTaxId,d.IssuerAddress);
        if(d.ExternalDocumentReference is { } external)
        {
            Ensure(25);Text(36,y,"DOCUMENTO FISCAL EXTERNO",10,true);y-=15;
            foreach(var value in Wrap(external,94)){Ensure(14);Text(36,y,value);y-=13;}
        }
        if(d.Series=="VTA"){Ensure(25);Text(36,y,"Consumidor final no identificado",10);y-=20;}
        else Party("RECEPTOR",d.ReceiverName,d.ReceiverTaxId,d.ReceiverAddress);
        Ensure(45);TableHeader();
        foreach(var l in details.Lines)
        {
            var product=Wrap(l.ProductName,31).Concat(Wrap(l.Sku??"Sin referencia",31)).ToArray();
            Ensure(32,true);
            Text(218,y,Qty(l.Quantity),8);Text(282,y,Money(l.Price),8);
            Text(357,y,$"{Qty(l.Discount)}/{Qty(l.TaxRate)}/{Qty(l.SurchargeRate)}%",8);
            Text(467,y,Money(l.Total),8,true);
            foreach(var value in product){Ensure(13,true);Text(42,y,value);y-=12;}
            foreach(var value in Wrap("Formato: "+(l.PresentationName??l.UnitCode),94))
            {Ensure(13,true);Text(42,y,value,8);y-=12;}
            foreach(var value in Wrap($"Base {Money(l.Net)} | IVA {Money(l.Tax)} | RE {Money(l.Surcharge)}",94))
            {Ensure(13,true);Text(42,y,value,8);y-=12;}
            foreach(var lot in details.Lots.Where(x=>x.DocumentLineId==l.Id))
            foreach(var value in Wrap($"Lote: {(lot.LotCode.Length==0?"Sin código":lot.LotCode)} | Caducidad: {lot.ExpiresOn:dd/MM/yyyy} | {Qty(lot.BaseQuantity)} {l.UnitCode}",94))
            {Ensure(13,true);Text(42,y,value,8);y-=12;}
            Rule(y);y-=15;
        }
        Ensure(55);Text(36,y,"DESGLOSE DE IMPUESTOS",12,true);y-=18;
        foreach(var g in details.Lines.GroupBy(l=>new {l.TaxRate,l.SurchargeRate}).OrderBy(g=>g.Key.TaxRate))
        {
            foreach(var value in Wrap($"IVA {Qty(g.Key.TaxRate)}% / RE {Qty(g.Key.SurchargeRate)}% | Base {Money(g.Sum(x=>x.Net))} | IVA {Money(g.Sum(x=>x.Tax))} | RE {Money(g.Sum(x=>x.Surcharge))}",94))
            {Ensure(14);Text(36,y,value,8);y-=13;}
        }
        Ensure(100);
        Fill(36,y-82,523,92,"0.91 0.92 0.98");
        Text(47,y-6,$"Base imponible: {Money(d.Net)} EUR",11);
        Text(47,y-23,$"IVA: {Money(d.Tax)} EUR     Recargo equivalencia: {Money(d.Surcharge)} EUR",10);
        Text(47,y-53,$"TOTAL DOCUMENTO: {Money(d.Total)} EUR",15,true);
        y-=100;
        Ensure(65);Text(36,y,"Conformidad de entrega (si procede):",10,true);y-=40;Rule(y);
        for(var i=0;i<pages.Count;i++)
        {
            page=pages[i];Rule(51);
            Text(36,38,"No es factura fiscal ni sustituye la facturación correspondiente.",9,true);
            Text(36,23,$"Página {i+1}/{pages.Count} | {Ref(d)}",8);
        }
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(" ",Enumerable.Range(0,pages.Count).Select(i=>$"{5+i*2} 0 R"))}] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Courier-Bold /Encoding /WinAnsiEncoding >>"};
        var imageId=5+pages.Count*2;
        for(var i=0;i<pages.Count;i++)
        {
            var body=pages[i].ToString();
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> {(logo is null?"":$"/XObject << /Logo {imageId} 0 R >>")} >> /Contents {6+i*2} 0 R >>");
            objects.Add($"<< /Length {Encoding.Latin1.GetByteCount(body)} >>\nstream\n{body}endstream");
        }
        if(logo is not null)objects.Add($"<< /Type /XObject /Subtype /Image /Width {logo.Width} /Height {logo.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {logo.Bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(logo.Bytes)}\nendstream");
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
        headers.Add(new object[]{"Tenant","Serie","Número","Referencia","Fecha UTC","NIF Cliente","Razón social"}.Concat(rates.SelectMany(r=>new object[]{$"Base IVA {Number(r)}%",$"Cuota IVA {Number(r)}%"})).Concat(new object[]{"Base imponible","Cuota IVA","Recargo equivalencia","Total","Estado de cobro","Cobrado","Pendiente","Medios de pago","Pedido origen","Documento origen","Fecha España (Europe/Madrid)","Referencia fiscal externa"}).ToArray());
        foreach(var d in report.Documents)
        {
            var p=pay[d.Id];var lines=lineGroups[d.Id];
            headers.Add(new object[]{tenant.ToString(),d.Series,d.Number,Ref(d),d.IssuedAt.ToString("yyyy-MM-dd HH:mm",Inv),d.ReceiverTaxId,d.ReceiverName}
              .Concat(rates.SelectMany(r=>new object[]{lines.Where(l=>l.Line.TaxRate==r).Sum(l=>l.Line.Net),lines.Where(l=>l.Line.TaxRate==r).Sum(l=>l.Line.Tax)}))
              .Concat(new object[]{d.Net,d.Tax,d.Surcharge,d.Total,p.Returned?"Devuelto":p.Pending==0?"Cobrado":p.Collected>0?"Parcial":"Pendiente",p.Collected,p.Pending,p.Methods,d.OrderId.ToString(),d.OriginalId?.ToString()??"",BusinessTime.Format(d.IssuedAt,"yyyy-MM-dd HH:mm zzz"),d.ExternalDocumentReference??""}).ToArray());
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
