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
    public void IncorrectSeparatorDirectiveIsRejected()
    {
        Assert.False(CatalogCsv.Parse("sep=,\n"+CatalogCsv.Header+"\nAgua;;;unit;1;10;true").CanConfirm);
    }
}
