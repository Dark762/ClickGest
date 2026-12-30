using System.Globalization;
using System.Text;
using ClickGest.Shared.Time;

namespace ClickGest.Application.Features.Operations;

public static class ManagementReportFiles
{
    public const string DefaultSections="dashboard,sales,products,clients,payments,documents,lines,taxes";
    public static readonly string[] AllowedSections=["dashboard","sales","products","clients","payments","documents","lines","taxes","inventory","suppliers"];
    private static readonly CultureInfo Es=CultureInfo.GetCultureInfo("es-ES");
    private static object M(decimal v)=>ReportWorkbook.Money(v);
    private static object P(decimal v)=>ReportWorkbook.Percent(v);
    private static object D(DateTime v)=>ReportWorkbook.DateTimeCell(BusinessTime.ToLocal(v).DateTime);
    private static string Ref(DocumentRow d)=>$"{d.Series}-{d.Year}-{d.Number:D6}";
    private static string Method(string m)=>m switch {"CASH"=>"Efectivo","CARD"=>"Tarjeta","TRANSFER"=>"Transferencia","OTHER"=>"Otro",_=>m};
    private static string State(DocumentPaymentExport p)=>p.Returned?"Devuelto":p.Pending==0?"Cobrado":p.Collected>0?"Parcial":"Pendiente";
    private static ReportSheet Table(string name,object[] header,IEnumerable<object[]> rows)=>new(name,[header,..rows]);

    internal static IReadOnlyList<ReportSheet> Sheets(ReportData report,DateOnly from,DateOnly to,IReadOnlySet<string> sections,bool dashboard)
    {
        var m=report.Management??throw new ArgumentException("Falta el resumen de gestión.");
        var docs=report.Documents;var map=docs.ToDictionary(x=>x.Id);var pay=report.Payments.ToDictionary(x=>x.DocumentId);
        var sheets=new List<ReportSheet>();
        if(dashboard)
        {
            sheets.Add(new("Dashboard",[
                [ReportWorkbook.Title("ClickGest | Informe de gestión")],
                [m.Company],
                [$"Período: {from:dd/MM/yyyy} – {to:dd/MM/yyyy} (Europe/Madrid)"],
                ["Ventas netas",M(docs.Sum(x=>x.Net)),"Ventas con impuestos",M(docs.Sum(x=>x.Total))],
                ["Cobros por fecha de pago",M(m.Payments.Sum(x=>x.Amount)),"Saldo pendiente actual (global)",M(m.Outstanding)],
                ["Documentos de venta",docs.Count(x=>x.OriginalId is null),"Documentos de devolución",docs.Count(x=>x.OriginalId is not null)],
                ["Generado",D(m.AsOf),"No es factura fiscal"],
                ["Las ventas incluyen devoluciones. El saldo pendiente actual no equivale a ventas menos cobros del período."],
                ["Gráficos editables; consulta las hojas de datos para filtrar o crear tablas dinámicas."]
            ],false));
        }
        bool Include(string section)=>sections.Contains(section);
        var monthly=to.DayNumber-from.DayNumber>31;
        DateTime Bucket(DateTime instantaneous){var d=BusinessTime.ToLocal(instantaneous).Date;return monthly?new DateTime(d.Year,d.Month,1):d;}
        var sales=docs.ToLookup(x=>Bucket(x.IssuedAt));var receipts=m.Payments.ToLookup(x=>Bucket(x.CollectedAt));
        if(Include("sales")||dashboard)
        {
            var start=monthly?new DateTime(from.Year,from.Month,1):from.ToDateTime(TimeOnly.MinValue);var last=to.ToDateTime(TimeOnly.MinValue);
            var rows=new List<object[]>();
            for(var day=start;day<=last;day=monthly?day.AddMonths(1):day.AddDays(1))
                rows.Add([day.ToString(monthly?"MM/yyyy":"dd/MM/yyyy",Es),ReportWorkbook.Date(day),M(sales[day].Sum(x=>x.Net)),M(sales[day].Sum(x=>x.Tax)),M(sales[day].Sum(x=>x.Surcharge)),M(sales[day].Sum(x=>x.Total)),M(receipts[day].Sum(x=>x.Amount)),sales[day].Count(x=>x.OriginalId is null)]);
            sheets.Add(Table("Ventas",["Período","Inicio período","Venta neta","IVA","Recargo equivalencia","Venta total","Cobros por fecha de pago","Documentos de venta"],rows));
        }
        if(Include("products")||dashboard)
            sheets.Add(Table("Productos",["Producto","SKU","Categoría","Unidad base","Cantidad neta","Venta neta","Venta total","ID producto"],report.Lines.GroupBy(x=>new {x.ProductId,x.Line.ProductName,x.Line.Sku,x.Line.CategoryName,x.Line.UnitCode})
                .OrderByDescending(g=>g.Sum(x=>x.Line.Net)).ThenBy(g=>g.Key.ProductName).Select(g=>new object[]{g.Key.ProductName,g.Key.Sku??"",g.Key.CategoryName??"Sin categoría",g.Key.UnitCode,g.Sum(x=>x.Line.BaseQuantity),M(g.Sum(x=>x.Line.Net)),M(g.Sum(x=>x.Line.Total)),g.Key.ProductId?.ToString()??""})));
        if(Include("clients"))
            sheets.Add(Table("Clientes",["Cliente (datos históricos)","NIF","Documentos de venta","Devoluciones","Venta neta","Venta total","Cobrado de estos documentos","Pendiente actual de estos documentos"],docs.GroupBy(x=>new {x.ReceiverName,x.ReceiverTaxId})
                .OrderByDescending(g=>g.Sum(x=>x.Net)).ThenBy(g=>g.Key.ReceiverName).Select(g=>new object[]{g.Key.ReceiverName,g.Key.ReceiverTaxId,g.Count(x=>x.OriginalId is null),g.Count(x=>x.OriginalId is not null),M(g.Sum(x=>x.Net)),M(g.Sum(x=>x.Total)),M(g.Sum(x=>pay[x.Id].Collected)),M(g.Sum(x=>pay[x.Id].Pending))})));
        if(Include("payments")||dashboard)
            sheets.Add(Table("Medios de pago",["Medio","Operaciones de cobro","Importe neto cobrado"],m.Payments.GroupBy(x=>x.Method).OrderByDescending(g=>g.Sum(x=>x.Amount)).Select(g=>new object[]{Method(g.Key),g.Count(),M(g.Sum(x=>x.Amount))})));
        if(Include("payments"))
            sheets.Add(Table("Cobros",["Fecha de cobro (Madrid)","Documento","Cliente","NIF","Medio de pago","Referencia de pago","Importe","ID cobro"],m.Payments.Select(x=>new object[]{D(x.CollectedAt),x.Reference,x.Customer,x.TaxId,Method(x.Method),x.PaymentReference??"",M(x.Amount),x.Id.ToString()})));
        if(Include("documents"))
            sheets.Add(Table("Documentos",["Documento","Fecha emisión (Madrid)","Cliente","NIF","Base imponible","IVA","Recargo equivalencia","Total","Estado actual","Cobrado actual","Pendiente actual","Referencia fiscal externa","ID documento","ID pedido","ID origen","Total exigible actual","Importe compensado actual"],docs.Select(x=>new object[]{Ref(x),D(x.IssuedAt),x.ReceiverName,x.ReceiverTaxId,M(x.Net),M(x.Tax),M(x.Surcharge),M(x.Total),State(pay[x.Id]),M(pay[x.Id].Collected),M(pay[x.Id].Pending),x.ExternalDocumentReference??"",x.Id.ToString(),x.OrderId.ToString(),x.OriginalId?.ToString()??"",M(x.OriginalId is null?pay[x.Id].Collected+pay[x.Id].Pending:0),M(x.OriginalId is null?x.Total-pay[x.Id].Collected-pay[x.Id].Pending:0)})));
        if(Include("lines"))
            sheets.Add(Table("Detalle",["Documento","Fecha emisión (Madrid)","NIF","Producto","SKU","Categoría","Unidad base","Presentación","Cantidad","Cantidad base","Precio unitario","Descuento","Base imponible","Tipo IVA","Cuota IVA","Tipo RE","Cuota RE","Total","Lotes","ID producto"],report.Lines.Select(x=>{var l=x.Line;var d=map[x.DocumentId];return new object[]{Ref(d),D(d.IssuedAt),d.ReceiverTaxId,l.ProductName,l.Sku??"",l.CategoryName??"",l.UnitCode,l.PresentationName??"",l.Quantity,l.BaseQuantity,M(l.Price),P(l.Discount),M(l.Net),P(l.TaxRate),M(l.Tax),P(l.SurchargeRate),M(l.Surcharge),M(l.Total),x.Lots,x.ProductId?.ToString()??""};})));
        if(Include("taxes"))
            sheets.Add(Table("Impuestos",["Tipo IVA","Tipo RE","Base imponible","Cuota IVA","Cuota RE","Total"],report.Lines.GroupBy(x=>new {x.Line.TaxRate,x.Line.SurchargeRate}).OrderBy(g=>g.Key.TaxRate).ThenBy(g=>g.Key.SurchargeRate).Select(g=>new object[]{P(g.Key.TaxRate),P(g.Key.SurchargeRate),M(g.Sum(x=>x.Line.Net)),M(g.Sum(x=>x.Line.Tax)),M(g.Sum(x=>x.Line.Surcharge)),M(g.Sum(x=>x.Line.Total))})));
        if(Include("inventory"))
        {
            sheets.Add(Table("Existencias actuales",["Producto","SKU","Unidad base","Existencia","Reservada","Disponible","Mínimo","Estado actual"],m.Stock.Select(x=>new object[]{x.Name,x.Sku??"",x.UnitCode??"",x.OnHand,x.Reserved,x.Available,x.MinimumAvailable,!x.IsActive?"Archivado":x.Available<=0?"Sin stock":x.Available<=x.MinimumAvailable?"Stock mínimo":"Disponible"})));
            sheets.Add(Table("Lotes actuales",["Producto","Lote","Caducidad","Unidad base","Existencia","Reservada","Disponible","Estado actual"],m.Lots.Select(x=>new object[]{x.ProductName,x.LotCode,x.ExpiresOn is DateTime date?ReportWorkbook.Date(date):"",x.UnitCode??"",x.OnHand,x.Reserved,x.Available,!x.ProductActive?"Archivado":x.IsExpired?"Caducado":x.Blocked?"Bloqueado":!x.ControlComplete?"Control incompleto":x.IsExpiring?"Próximo a caducar":"Disponible"})));
        }
        if(Include("suppliers"))
        {
            sheets.Add(Table("Proveedores",["Proveedor (datos históricos)","Recepciones confirmadas","Líneas"],m.Receipts.GroupBy(x=>x.SupplierName??"Sin nombre").OrderByDescending(g=>g.Count()).Select(g=>new object[]{g.Key,g.Count(),g.Sum(r=>r.LineCount)})));
            sheets.Add(Table("Recepciones",["Proveedor","Referencia proveedor","Fecha confirmación (Madrid)","Líneas","ID recepción"],m.Receipts.Select(x=>new object[]{x.SupplierName??"",x.Reference??"",x.ConfirmedAt is DateTime date?D(date):"",x.LineCount,x.Id.ToString()})));
        }
        if(!dashboard)sheets.Insert(0,new ReportSheet("Información",[
            [ReportWorkbook.Title("ClickGest | Datos de gestión")],[m.Company],[$"Período: {from:dd/MM/yyyy} – {to:dd/MM/yyyy} (Europe/Madrid)"],
            ["Generado",D(m.AsOf)],["Ventas por emisión; cobros por fecha de pago; saldos e inventario a fecha de consulta."],["No es factura fiscal."]
        ],false));
        return sheets;
    }

    public static byte[] Excel(ReportData report,DateOnly from,DateOnly to,IReadOnlySet<string> sections,bool dashboard)
    {
        var sheets=Sheets(report,from,to,sections,dashboard);
        var charts=new List<ReportChart>();
        if(dashboard)
        {
            void Add(string name,string title,int[] values,bool horizontal)
            {
                var count=sheets.Single(s=>s.Name==name).Rows.Count-1;
                if(count>0)charts.Add(new(title,name,0,values,Math.Min(count,name=="Ventas"?367:10),10+18*charts.Count,horizontal));
            }
            Add("Ventas","Evolución de ventas netas y cobros",[2,6],false);
            Add("Productos","Productos con mayor venta neta",[5],true);
            Add("Medios de pago","Cobros por medio de pago",[2],true);
        }
        return ReportWorkbook.Write(sheets,charts);
    }

    public static byte[] Pdf(ReportData report,DateOnly from,DateOnly to,IReadOnlySet<string> sections,DocumentLogo? logo)
    {
        var m=report.Management??throw new ArgumentException("Falta el resumen de gestión.");
        var summaries=Sheets(report,from,to,sections,true);
        var pages=new List<StringBuilder>();StringBuilder page=null!;int y=0;
        string Safe(string? s)=>new((s??"").Where(c=>!char.IsControl(c)).ToArray());
        string Format(object? v)=>v is ReportCell r?Format(r.Value):v is decimal d?d.ToString("N2",Es):v is DateTime date?date.ToString("dd/MM/yyyy HH:mm",Es):Convert.ToString(v,Es)??"";
        void Text(int x,int top,string val,int size=10,bool bold=false)
        {
            var escaped=Safe(val).Replace("\\","\\\\").Replace("(","\\(").Replace(")","\\)");
            page.Append($"BT /{(bold?"F2":"F1")} {size} Tf 1 0 0 1 {x} {top} Tm ({escaped}) Tj ET\n");
        }
        void Fill(int x,int bottom,int w,int h,string color)=>page.Append($"{color} rg {x} {bottom} {w} {h} re f 0.10 0.12 0.20 rg\n");
        void NewPage()
        {
            page=new();pages.Add(page);Fill(35,748,525,62,"0.91 0.92 0.98");
            Text(45,787,"CLICKGEST | INFORME DE GESTIÓN",18,true);Text(45,769,"DOCUMENTO COMERCIAL NO FISCAL",10,true);
            if(logo is not null){var scale=Math.Min(75d/logo.Width,40d/logo.Height);var w=Math.Max(1,(int)(logo.Width*scale));var h=Math.Max(1,(int)(logo.Height*scale));page.Append($"q {w} 0 0 {h} {550-w} 760 cm /Logo Do Q\n");}
            Text(35,729,m.Company.Length>90?m.Company[..90]:m.Company,11,true);
            Text(35,711,$"{from:dd/MM/yyyy} – {to:dd/MM/yyyy} | Madrid | Generado: {BusinessTime.Format(m.AsOf)}");y=690;
        }
        void Ensure(int height){if(y-height<65)NewPage();}
        void Section(string title){Ensure(50);Fill(35,y-23,525,26,"0.88 0.90 0.96");Text(43,y-15,title,12,true);y-=37;}
        void Line(string label,string value){Ensure(24);Text(42,y,label,10);Text(390,y,value,10,true);y-=20;}
        string Money(decimal v)=>v.ToString("N2",Es)+" EUR";
        NewPage();Section("Resumen comercial");
        Line("Ventas netas (incluye devoluciones)",Money(report.Documents.Sum(x=>x.Net)));
        Line("Ventas con impuestos",Money(report.Documents.Sum(x=>x.Total)));
        Line("Cobros por fecha de pago",Money(m.Payments.Sum(x=>x.Amount)));
        Line("Saldo pendiente actual (global)",Money(m.Outstanding));
        Line("Documentos de venta",report.Documents.Count(x=>x.OriginalId is null).ToString(Es));
        Text(42,y,"El saldo pendiente no es la diferencia entre ventas y cobros del período.",9);y-=31;
        void Bars(string name,string title,int valueColumn,int count)
        {
            var sheet=summaries.FirstOrDefault(x=>x.Name==name);if(sheet is null)return;
            var rows=sheet.Rows.Skip(1).Take(count).ToArray();Section(title);
            if(rows.Length==0){Line("Sin datos para el período","");return;}
            decimal Value(object[] r)=>Convert.ToDecimal(r[valueColumn] is ReportCell v?v.Value:r[valueColumn],Es);
            var max=rows.Max(r=>Math.Abs(Value(r)));
            foreach(var r in rows){Ensure(34);var label=Format(r[0]);Text(42,y,label.Length>45?label[..45]:label,9);Text(420,y,Money(Value(r)),9,true);var width=max==0?0:(int)(Math.Abs(Value(r))/max*260);if(width>0)Fill(42,y-12,width,7,Value(r)<0?"0.85 0.28 0.28":"0.32 0.26 0.79");y-=28;}
        }
        if(sections.Contains("sales")||sections.Contains("dashboard"))
        {
            var sales=summaries.Single(s=>s.Name=="Ventas");Section("Ventas y cobros por período");
            foreach(var r in sales.Rows.Skip(1)){Ensure(22);Text(42,y,Format(r[0]),9);Text(170,y,"Venta neta: "+Format(r[2]),9);Text(360,y,"Cobros: "+Format(r[6]),9);y-=16;}
        }
        if(sections.Contains("products")||sections.Contains("dashboard"))Bars("Productos","Top 10 productos por venta neta",5,10);
        if(sections.Contains("clients"))Bars("Clientes","Top 10 clientes por venta neta",4,10);
        if(sections.Contains("payments")||sections.Contains("dashboard"))Bars("Medios de pago","Cobros por medio de pago",2,20);
        if(sections.Contains("taxes"))
        {
            Section("Desglose de impuestos");
            foreach(var r in summaries.Single(s=>s.Name=="Impuestos").Rows.Skip(1)){Ensure(24);Text(42,y,$"IVA {Format(r[0])}%  RE {Format(r[1])}%",9);Text(180,y,"Base: "+Format(r[2]),9);Text(315,y,"IVA: "+Format(r[3]),9);Text(450,y,"RE: "+Format(r[4]),9);y-=18;}
        }
        if(sections.Contains("inventory"))
        {
            Section("Inventario actual (consulta)");
            Line("Productos activos",m.Stock.Count(x=>x.IsActive).ToString(Es));
            Line("Productos sin stock disponible",m.Stock.Count(x=>x.IsActive&&x.Available<=0).ToString(Es));
            Line("Lotes caducados con existencias",m.Lots.Count(x=>x.IsExpired&&x.OnHand>0).ToString(Es));
            Line("Lotes próximos a caducar con existencias",m.Lots.Count(x=>x.IsExpiring&&x.OnHand>0).ToString(Es));
        }
        if(sections.Contains("suppliers"))
        {
            Section("Recepciones confirmadas por proveedor");
            foreach(var g in m.Receipts.GroupBy(x=>x.SupplierName??"Sin nombre").OrderByDescending(g=>g.Count()).Take(20)){var label=g.Key.Length>55?g.Key[..55]:g.Key;Line(label,g.Count().ToString(Es));}
        }
        Ensure(32);Text(42,y,"Resumen para imprimir. Para todos los registros y líneas, utiliza Excel.",9); 
        for(int i=0;i<pages.Count;i++){page=pages[i];Text(35,35,$"ClickGest | Documento comercial no fiscal | Página {i+1}/{pages.Count}",9);}
        var objects=new List<string>{"<< /Type /Catalog /Pages 2 0 R >>",$"<< /Type /Pages /Count {pages.Count} /Kids [{string.Join(" ",Enumerable.Range(0,pages.Count).Select(i=>$"{5+i*2} 0 R"))}] >>","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>","<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"};
        var imageId=5+pages.Count*2;
        for(int i=0;i<pages.Count;i++){var body=pages[i].ToString();objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> {(logo is null?"":$"/XObject << /Logo {imageId} 0 R >>")} >> /Contents {6+i*2} 0 R >>");objects.Add($"<< /Length {Encoding.Latin1.GetByteCount(body)} >>\nstream\n{body}endstream");}
        if(logo is not null)objects.Add($"<< /Type /XObject /Subtype /Image /Width {logo.Width} /Height {logo.Height} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {logo.Bytes.Length} >>\nstream\n{Encoding.Latin1.GetString(logo.Bytes)}\nendstream");
        using var buffer=new MemoryStream();void Write(string s)=>buffer.Write(Encoding.Latin1.GetBytes(s));
        Write("%PDF-1.4\n%âãÏÓ\n");var offsets=new List<long>{0};
        for(int i=0;i<objects.Count;i++){offsets.Add(buffer.Position);Write($"{i+1} 0 obj\n{objects[i]}\nendobj\n");}
        var xref=buffer.Position;Write($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");foreach(var offset in offsets.Skip(1))Write($"{offset:D10} 00000 n \n");Write($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");return buffer.ToArray();
    }
}
