using ClickGest.Application.Features.Catalog;
using Xunit;

namespace ClickGest.Application.UnitTests;
public sealed class CatalogCsvTests
{
    [Fact]
    public void ParseAcceptsQuotedFieldsAndDecimalTaxAndReportsDuplicates()
    {
        var csv=CatalogCsv.Header+"\r\n\"Tomate; fresco\";T-1;;kg;2,50;5,25;true\r\nOtro;t-1;;unit;1;21;true";
        var preview=CatalogCsv.Parse(csv);
        Assert.Equal(2,preview.Rows.Length);
        Assert.Equal("Tomate; fresco",preview.Rows[0].Name);
        Assert.Equal(5.25m,preview.Rows[0].Tax);
        Assert.False(preview.CanConfirm);
        Assert.NotEmpty(preview.Rows[1].Errors);
        Assert.True(CatalogCsv.Parse(CatalogCsv.Header+"\nAgua;;;unit;1;10;true").CanConfirm);
        Assert.Equal("\"'=1+1\"",CatalogCsv.Cell("=1+1"));
    }
    [Theory]
    [InlineData("Nombre,SKU,Categoria,Unidad,Precio,Impuesto,Activo\nAgua,00021,,unit,1.25,10,Sí")]
    [InlineData("sep=;\r\nNombre;SKU;Categoria;Unidad;Precio;Impuesto;Activo\r\nAgua;00021;;unit;1,25;10;Verdadero")]
    [InlineData("sep=,\nNombre,SKU,Categoria,Unidad,Precio,Impuesto,Activo\nAgua,00021,,unit,1.25,10,1")]
    public void AlternateSeparatorsAndExcelStatesAreAccepted(string csv)
    {
        var preview=CatalogCsv.Parse(csv);
        Assert.True(preview.CanConfirm);
        var row=Assert.Single(preview.Rows);
        Assert.Equal("00021",row.Sku);
        Assert.Equal(1.25m,row.Price);
        Assert.True(row.IsActive);
    }
    [Theory]
    [InlineData("Unidad","unit")]
    [InlineData("Caja","box")]
    [InlineData("Paquete","pack")]
    [InlineData("Kilogramo","kg")]
    [InlineData("Litro","l")]
    [InlineData("Metro","m")]
    public void DescriptionsAreNormalizedAndBlankCategoryIsInformational(string label,string code)
    {
        var preview=CatalogCsv.Parse(CatalogCsv.Header+$"\nProducto;;;{label};1;21;Sí");
        Assert.True(preview.CanConfirm);
        Assert.Equal(1,preview.UncategorizedCount);
        Assert.Equal(code,Assert.Single(preview.Rows).UnitCode);
        Assert.Null(Assert.Single(preview.Rows).Category);
    }
    [Fact]
    public void CommercialReportIncludesGrossPriceAndSafeText()
    {
        ProductRow[] products=[new(Guid.NewGuid(),"=1+1","0007",null,null,"unit",2.50m,5.25m,true,1),
            new(Guid.NewGuid(),"Pendiente",null,null,null,"kg",1m,null,false,1)];
        Assert.Equal(2.63m,CatalogReport.PriceWithTax(products[0]));
        Assert.Null(CatalogReport.PriceWithTax(products[1]));
        var csv=System.Text.Encoding.UTF8.GetString(CatalogReport.Csv(products));
        Assert.Contains("Precio con impuestos",csv);
        Assert.Contains("\"'=1+1\";\"0007\"",csv);
        Assert.Contains("2,63",csv);
        Assert.NotEqual(CatalogReport.Hash(products),CatalogReport.Hash([products[0] with {BasePrice=3m},products[1]]));
        using var buffer=new MemoryStream(CatalogReport.Excel(products));
        using var zip=new System.IO.Compression.ZipArchive(buffer,System.IO.Compression.ZipArchiveMode.Read);
        using var sheet=zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        System.Xml.Linq.XNamespace ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var doc=System.Xml.Linq.XDocument.Load(sheet);
        var cells=doc.Descendants(ns+"c").ToDictionary(x=>(string)x.Attribute("r")!);
        Assert.Equal("inlineStr",(string?)cells["A2"].Attribute("t"));
        Assert.Equal("=1+1",cells["A2"].Descendants(ns+"t").Single().Value);
        Assert.Equal("0007",cells["B2"].Descendants(ns+"t").Single().Value);
        Assert.Equal("n",(string?)cells["G2"].Attribute("t"));
        Assert.Equal("2.63",cells["G2"].Element(ns+"v")?.Value);
        Assert.Empty(doc.Descendants(ns+"f"));
    }

    [Fact]
    public void IncorrectSeparatorDirectiveIsRejected()
    {
        Assert.False(CatalogCsv.Parse("sep=,\n"+CatalogCsv.Header+"\nAgua;;;unit;1;10;true").CanConfirm);
    }
}
