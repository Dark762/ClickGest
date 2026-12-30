using System.IO.Compression;
using System.Xml.Linq;
using ClickGest.Application.Features.Operations;
using Xunit;

namespace ClickGest.Application.UnitTests;

public class ManagementReportTests
{
    private static ReportData Data()
    {
        var tenant=Guid.NewGuid();var id=Guid.NewGuid();var order=Guid.NewGuid();
        var d=new DocumentRow(id,order,null,"ALB",2026,1,new DateTime(2026,12,1,13,0,0,DateTimeKind.Utc),"Empresa","B123","Madrid","=Cliente","X123","Madrid",100,21,0,121);
        var l=new DocumentLine(Guid.NewGuid(),Guid.NewGuid(),"Producto","00001","Bebidas","unit",null,2,2,50,0,21,0,100,21,0,121);
        var m=new ManagementExportData("Empresa",new DateTime(2026,12,28,12,0,0,DateTimeKind.Utc),
            [new(Guid.NewGuid(),"ALB-2026-000001","=Cliente","X123",40,"CASH","=referencia",new DateTime(2026,12,5,12,0,0,DateTimeKind.Utc)),
             new(Guid.NewGuid(),"ALB-2026-000002","Otro","X456",50,"CARD",null,new DateTime(2026,12,10,12,0,0,DateTimeKind.Utc))],81,[],[],[]);
        return new([d],[new(id,l,"",tenant)],[new(id,40,81,"CASH",false)],m);
    }
    private static readonly XNamespace X="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static XDocument Read(ZipArchive z,string path){using var stream=z.GetEntry(path)!.Open();return XDocument.Load(stream);}
    [Fact]
    public void Excel_contains_editable_charts_tables_and_period_payments()
    {
        var data=Data();var selected=ManagementReportFiles.DefaultSections.Split(',').ToHashSet();
        using var buffer=new MemoryStream(ManagementReportFiles.Excel(data,new(2026,12,1),new(2026,12,31),selected,true));
        using var z=new ZipArchive(buffer,ZipArchiveMode.Read);
        var names=Read(z,"xl/workbook.xml").Descendants(X+"sheet").Select(x=>(string?)x.Attribute("name")).ToArray();
        Assert.Equal("Dashboard",names[0]);Assert.Contains("Cobros",names);Assert.Contains("Detalle",names);
        Assert.NotNull(z.GetEntry("xl/charts/chart1.xml"));Assert.NotNull(z.GetEntry("xl/tables/table2.xml"));
        var summary=Read(z,"xl/worksheets/sheet1.xml");
        Assert.Equal("90",summary.Descendants(X+"c").Single(x=>(string?)x.Attribute("r")=="B5").Element(X+"v")!.Value);
        Assert.Equal("81",summary.Descendants(X+"c").Single(x=>(string?)x.Attribute("r")=="D5").Element(X+"v")!.Value);
        foreach(var entry in z.Entries.Where(x=>x.FullName.EndsWith(".xml")||x.FullName.EndsWith(".rels")))
        {using var stream=entry.Open();Assert.NotNull(XDocument.Load(stream).Root);}
        var docIndex=Array.IndexOf(names,"Documentos")+1;
        var doc=Read(z,$"xl/worksheets/sheet{docIndex}.xml");
        Assert.Empty(doc.Descendants(X+"f"));Assert.Contains(doc.Descendants(X+"t"),x=>x.Value=="=Cliente");
    }
    [Fact]
    public void Empty_report_and_pdf_are_valid_and_accounting_columns_remain()
    {
        var data=Data();var empty=new ReportData([],[],[],data.Management! with {Payments=[]});
        var sections=new HashSet<string>{"dashboard","products","payments"};
        using var memory=new MemoryStream(ManagementReportFiles.Excel(empty,new(2026,12,1),new(2026,12,1),sections,true));
        using var z=new ZipArchive(memory,ZipArchiveMode.Read);
        Assert.NotNull(z.GetEntry("xl/worksheets/sheet1.xml"));
        var pdf=ManagementReportFiles.Pdf(empty,new(2026,12,1),new(2026,12,1),sections,null);
        Assert.StartsWith("%PDF-1.4",System.Text.Encoding.Latin1.GetString(pdf));
        var exported=CommercialFiles.Export(Guid.NewGuid(),data,"xlsx");
        using var accounting=new ZipArchive(new MemoryStream(exported.Bytes),ZipArchiveMode.Read);
        Assert.Equal(new[]{"Cabeceras","Lineas"},Read(accounting,"xl/workbook.xml").Descendants(X+"sheet").Select(x=>(string)x.Attribute("name")!).ToArray());
        Assert.Equal("Tenant",Read(accounting,"xl/worksheets/sheet1.xml").Descendants(X+"t").First().Value);
    }
}
