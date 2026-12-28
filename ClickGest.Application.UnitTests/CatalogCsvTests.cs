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
}
