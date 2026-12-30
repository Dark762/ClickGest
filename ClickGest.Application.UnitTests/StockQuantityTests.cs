using ClickGest.Shared.Inventory;
using Xunit;

namespace ClickGest.Application.UnitTests;

public sealed class StockQuantityTests
{
    [Theory]
    [InlineData("unit")][InlineData("box")][InlineData("pack")][InlineData("bottle")][InlineData("pallet")]
    public void CountableUnitsRequireIntegers(string code)
    {
        Assert.True(StockQuantity.Valid(5m,code));
        Assert.False(StockQuantity.Valid(0.9m,code));
        Assert.Equal("1",StockQuantity.Step(code));
        Assert.False(StockQuantity.ValidFactor(3.5m,code));
        Assert.Equal(9m,StockQuantity.Reservable(9.999996m,code));
    }
    [Theory]
    [InlineData("kg")][InlineData("g")][InlineData("l")][InlineData("ml")][InlineData("m")]
    public void MeasuresAdmitThreeDecimalPlaces(string code)
    {
        Assert.True(StockQuantity.Valid(0.850m,code));
        Assert.False(StockQuantity.Valid(0.8501m,code));
        Assert.Equal("0.001",StockQuantity.Step(code));
        Assert.True(StockQuantity.ValidFactor(0.125m,code));
        Assert.Equal(0.850m,StockQuantity.Reservable(0.8509m,code));
        Assert.Equal(0.250m,StockQuantity.Convert(2m,code,0.125m,true));
        Assert.Null(StockQuantity.Convert(0.5m,code,0.125m,true));
    }
    [Fact]
    public void RejectsUnknownUnitsAndImpreciseConversions()
    {
        Assert.False(StockQuantity.Valid(1m,"unknown"));
        Assert.False(StockQuantity.Valid(1m,null));
        Assert.Null(StockQuantity.Convert(2m,"unit",0.5m,true));
        Assert.Null(StockQuantity.Convert(1m,"l",0.0001m,true));
        Assert.Equal(12m,StockQuantity.Convert(2m,"unit",6m,true));
        Assert.Equal(0m,StockQuantity.Reservable(20m,null));
    }
    [Fact]
    public void DisplaysBaseQuantityWithReadableSpanishUnits()
    {
        Assert.Equal("6 unidades",StockQuantity.FormatWithUnit(6m,"unit"));
        Assert.Equal("1 unidad",StockQuantity.FormatWithUnit(1m,"unit"));
        Assert.Equal("0,85 litros",StockQuantity.FormatWithUnit(0.850m,"l"));
        Assert.Equal("2 cajas",StockQuantity.FormatWithUnit(2m,"box"));
        Assert.Equal("1 palé",StockQuantity.FormatWithUnit(1m,"pallet"));
        Assert.Equal("2 palés",StockQuantity.FormatWithUnit(2m,"pallet"));
        Assert.Equal("-1 unidad",StockQuantity.FormatWithUnit(-1m,"unit"));
        Assert.Equal("6 (unidad no definida)",StockQuantity.FormatWithUnit(6m,null));
    }
}
