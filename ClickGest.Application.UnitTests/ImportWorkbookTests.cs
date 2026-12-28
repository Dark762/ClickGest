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
        var values=products?new[]{"Agua","00021","","Unidad","1.25","10","Sí"}:
            new[]{"Comercial","","","Ana","ventas@example.com","00123","Calle; 2","No"};
        var bytes=Fill(ImportWorkbook.Template(header,products),values);
        var csv=ImportWorkbook.ToCsv(bytes,header);
        if(products)
        {
            var preview=CatalogCsv.Parse(csv);Assert.True(preview.CanConfirm);
            Assert.Equal("00021",Assert.Single(preview.Rows).Sku);
            Assert.Equal(1.25m,Assert.Single(preview.Rows).Price);
            Assert.Equal("unit",Assert.Single(preview.Rows).UnitCode);
            Assert.Equal(1,preview.UncategorizedCount);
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
    [Fact]
    public void TemplateListsAreHiddenAndUseNamedRangesRatherThanInlineCsv()
    {
        var categories=new[]{"Bebidas, agua","Categoría con ; y < símbolos","=Texto"};
        var template=ImportWorkbook.Template(CatalogCsv.Header,true,categories);
        using var buffer=new MemoryStream(template);
        using var zip=new ZipArchive(buffer,ZipArchiveMode.Read);
        XDocument Read(string path){using var stream=zip.GetEntry(path)!.Open();return XDocument.Load(stream);}
        var workbook=Read("xl/workbook.xml");
        Assert.Equal("hidden",(string?)workbook.Descendants(S+"sheet").Last().Attribute("state"));
        Assert.Contains(workbook.Descendants(S+"definedName"),x=>(string?)x.Attribute("name")=="CG_Categorias"&&x.Value=="'Listas'!$A$1:$A$3");
        var data=Read("xl/worksheets/sheet1.xml");
        Assert.Contains(data.Descendants(S+"dataValidation"),x=>(string?)x.Attribute("sqref")=="C2:C501"&&x.Element(S+"formula1")?.Value=="CG_Categorias");
        var lists=Read("xl/worksheets/sheet2.xml");
        foreach(var category in categories)Assert.Contains(lists.Descendants(S+"t"),x=>x.Value==category);
        Assert.Contains(lists.Descendants(S+"t"),x=>x.Value=="Kilogramo");
        Assert.Empty(lists.Descendants(S+"f"));
        Assert.Empty(CatalogCsv.Parse(ImportWorkbook.ToCsv(template,CatalogCsv.Header)).Rows);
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
