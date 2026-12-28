using ClickGest.Application.Common;
using ClickGest.Application.Features.Catalog;
using ClickGest.Application.Features.Parties;
using System.IO.Compression;
using System.Xml.Linq;
using Xunit;

namespace ClickGest.Application.UnitTests;

public sealed class ImportWorkbookTests
{
    private static readonly XNamespace S="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TemplateContainsRealColumnsAndConvertsFilledRows(bool products)
    {
        var header=products?CatalogCsv.Header:PartyCsv.Header;
        var values=products?new[]{"Agua","00021","","unit","1.25","10","Sí"}:
            new[]{"Comercial","","","Ana","ventas@example.com","00123","Calle; 2","No"};
        var bytes=Fill(ImportWorkbook.Template(header,products),values);
        var csv=ImportWorkbook.ToCsv(bytes,header);
        if(products)
        {
            var preview=CatalogCsv.Parse(csv);Assert.True(preview.CanConfirm);
            Assert.Equal("00021",Assert.Single(preview.Rows).Sku);
            Assert.Equal(1.25m,Assert.Single(preview.Rows).Price);
        }
        else
        {
            var preview=PartyCsv.Parse(csv);Assert.True(preview.CanConfirm);
            var input=Assert.Single(preview.Rows).Input!;
            Assert.Equal("00123",input.Phone);
            Assert.Equal("Calle; 2",input.Address);
            Assert.False(input.IsActive);
        }
    }
    [Fact]
    public void ExcelBooleanAndNumericCellsAndSharedStringsAreRead()
    {
        var template=ImportWorkbook.Template(CatalogCsv.Header,true);
        var bytes=Edit(template,(zip,sheet)=>{
            var data=sheet.Root!.Element(S+"sheetData")!;
            data.Add(new XElement(S+"row",new XAttribute("r",2),
                Cell("A2","s","0"),Cell("B2","s","1"),Cell("D2","s","2"),
                Cell("E2","n","2.5"),Cell("F2","n","5.25"),Cell("G2","b","1")));
            using var output=zip.CreateEntry("xl/sharedStrings.xml").Open();
            new XElement(S+"sst",new[]{"Tomate","0007","kg"}.Select(x=>new XElement(S+"si",new XElement(S+"t",x)))).Save(output);
        });
        var preview=CatalogCsv.Parse(ImportWorkbook.ToCsv(bytes,CatalogCsv.Header));
        Assert.True(preview.CanConfirm);var row=Assert.Single(preview.Rows);
        Assert.Equal("0007",row.Sku);Assert.Equal(5.25m,row.Tax);Assert.True(row.IsActive);
    }
    [Fact]
    public void FormulaAndAnotherTemplateAreRejected()
    {
        var template=ImportWorkbook.Template(CatalogCsv.Header,true);
        var broken=Edit(template,(_,sheet)=>sheet.Root!.Element(S+"sheetData")!.Add(new XElement(S+"row",new XAttribute("r",2),
            new XElement(S+"c",new XAttribute("r","A2"),new XElement(S+"f","1+1"),new XElement(S+"v",2)))));
        Assert.Throws<InvalidDataException>(()=>ImportWorkbook.ToCsv(broken,CatalogCsv.Header));
        Assert.Throws<InvalidDataException>(()=>ImportWorkbook.ToCsv(template,PartyCsv.Header));
    }
    private static XElement Cell(string address,string type,string value)=>new(S+"c",new XAttribute("r",address),new XAttribute("t",type),new XElement(S+"v",value));
    private static byte[] Fill(byte[] template,string[] values)=>Edit(template,(_,sheet)=>{
        var data=sheet.Root!.Element(S+"sheetData")!;
        Assert.Equal(values.Length,data.Element(S+"row")!.Elements(S+"c").Count());
        data.Add(new XElement(S+"row",new XAttribute("r",2),values.Select((x,i)=>new XElement(S+"c",new XAttribute("r",$"{(char)('A'+i)}2"),new XAttribute("t","inlineStr"),new XElement(S+"is",new XElement(S+"t",x))))));
    });
    private static byte[] Edit(byte[] template,Action<ZipArchive,XDocument> edit)
    {
        using var buffer=new MemoryStream();buffer.Write(template);buffer.Position=0;
        using(var zip=new ZipArchive(buffer,ZipArchiveMode.Update,true))
        {
            var entry=zip.GetEntry("xl/worksheets/sheet1.xml")!;XDocument sheet;
            using(var input=entry.Open())sheet=XDocument.Load(input);
            entry.Delete();edit(zip,sheet);
            using var output=zip.CreateEntry("xl/worksheets/sheet1.xml").Open();sheet.Save(output);
        }
        return buffer.ToArray();
    }
}
