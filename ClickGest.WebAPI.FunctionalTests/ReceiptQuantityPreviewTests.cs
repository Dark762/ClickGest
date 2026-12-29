using App.Shared.Services;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class ReceiptQuantityPreviewTests
{
    [Fact]
    public void ConvertsPresentationToBaseQuantity()
    {
        Assert.Equal(12m,ReceiptQuantityPreview.Calculate(2m,"unit",6m,true));
        Assert.Equal(0.850m,ReceiptQuantityPreview.Calculate(0.850m,"l",1m,false));
        Assert.Equal(0.75m,ReceiptQuantityPreview.Calculate(3m,"kg",0.25m,true));
        Assert.Equal(0.001m,ReceiptQuantityPreview.Calculate(0.001m,"g",1m,false));
        Assert.Equal(1_000_000_000m,ReceiptQuantityPreview.Calculate(1_000_000m,"unit",1000m,true));
    }

    [Fact]
    public void RejectsUnrepresentableAmountsWithoutRoundingOrOverflow()
    {
        Assert.Null(ReceiptQuantityPreview.Calculate(null,"unit",1m,false));
        Assert.Null(ReceiptQuantityPreview.Calculate(0m,"unit",1m,false));
        Assert.Null(ReceiptQuantityPreview.Calculate(-1m,"unit",1m,false));
        Assert.Null(ReceiptQuantityPreview.Calculate(0.9m,"unit",1m,false));
        Assert.Null(ReceiptQuantityPreview.Calculate(0.8m,"l",1m,true));
        Assert.Null(ReceiptQuantityPreview.Calculate(0.0001m,"l",1m,false));
        Assert.Null(ReceiptQuantityPreview.Calculate(2m,"unit",0.5m,true));
        Assert.Null(ReceiptQuantityPreview.Calculate(1m,"kg",0.0001m,true));
        Assert.Null(ReceiptQuantityPreview.Calculate(1m,"unit",0m,true));
        Assert.Null(ReceiptQuantityPreview.Calculate(1_000_000_000m,"unit",2m,true));
        Assert.Null(ReceiptQuantityPreview.Calculate(1_000_000_001m,"kg",0.1m,true));
        Assert.Null(ReceiptQuantityPreview.Calculate(1m,"unit",decimal.MaxValue,true));
        Assert.Null(ReceiptQuantityPreview.Calculate(1m,null,1m,false));
    }
}
