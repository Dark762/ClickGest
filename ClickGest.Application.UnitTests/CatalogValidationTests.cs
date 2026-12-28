using ClickGest.Application.Features.Catalog;
using Xunit;

namespace ClickGest.Application.UnitTests;

public sealed class CatalogValidationTests
{
    [Fact]
    public void NewProductRequiresIdentityUnitPriceAndTax()
    {
        var valid=new ProductInput("Aceite","ACE-1",null,"unit",3.50m,21);
        Assert.True(CatalogValidation.Product(valid));
        Assert.True(CatalogValidation.Product(valid with { Sku=null }));
        Assert.True(CatalogValidation.Product(valid with { Sku="" }));
        Assert.True(CatalogValidation.Product(valid with { Sku=" \t " }));
        Assert.True(CatalogValidation.Product(valid with { Sku=new string('A',50) }));
        Assert.False(CatalogValidation.Product(valid with { Sku=new string('A',51) }));
        Assert.False(CatalogValidation.Product(valid with { Name=" " }));
        Assert.False(CatalogValidation.Product(valid with { UnitCode="unknown" }));
        Assert.False(CatalogValidation.Product(valid with { BasePrice=-1m }));
        Assert.False(CatalogValidation.Product(valid with { BasePrice=1.001m }));
        Assert.False(CatalogValidation.Product(valid with { TaxPercentage=null }));
        Assert.False(CatalogValidation.Product(valid with { TaxPercentage=101 }));
        Assert.False(CatalogValidation.Product(valid with { TaxPercentage=-0.01m }));
        Assert.False(CatalogValidation.Product(valid with { TaxPercentage=100.01m }));
        Assert.False(CatalogValidation.Product(valid with { TaxPercentage=5.251m }));
        Assert.True(CatalogValidation.Product(valid with { TaxPercentage=0m }));
        Assert.True(CatalogValidation.Product(valid with { TaxPercentage=5.25m }));
        Assert.True(CatalogValidation.Product(valid with { TaxPercentage=21.5m }));
        Assert.True(CatalogValidation.Product(valid with { TaxPercentage=100m }));
        Assert.False(CatalogValidation.Product(valid with { CategoryId=Guid.Empty }));
        Assert.False(CatalogValidation.Category(new(" ")));
        Assert.True(CatalogValidation.Category(new(" Bebidas ")));
    }

    [Fact]
    public void PresentationRequiresPositiveExactConversionAndPrice()
    {
        var input=new PresentationInput("Caja","box",24m,20m,"001234");
        Assert.True(CatalogValidation.Presentation(input));
        Assert.True(CatalogValidation.Presentation(input with {BaseQuantity=.125m,Barcode=null}));
        Assert.False(CatalogValidation.Presentation(input with {BaseQuantity=0}));
        Assert.False(CatalogValidation.Presentation(input with {BaseQuantity=.1234567m}));
        Assert.False(CatalogValidation.Presentation(input with {Price=1.001m}));
        Assert.False(CatalogValidation.Presentation(input with {UnitCode="unknown"}));
    }
}
