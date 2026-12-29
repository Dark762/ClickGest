using App.Shared.Services;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class ReceiptQuantityPreviewTests
{
    [Fact]
    public void ConvertsPresentationToBaseQuantity()
    {
        Assert.Equal(12m,ReceiptQuantityPreview.Calculate(2m,6m));
        Assert.Equal(1.25m,ReceiptQuantityPreview.Calculate(1.25m,1m));
        Assert.Equal(0.75m,ReceiptQuantityPreview.Calculate(3m,0.25m));
        Assert.Equal(0.000001m,ReceiptQuantityPreview.Calculate(0.000001m,1m));
        Assert.Equal(1_000_000_000m,ReceiptQuantityPreview.Calculate(1_000_000m,1000m));
    }

    [Fact]
    public void RejectsUnrepresentableAmountsWithoutRoundingOrOverflow()
    {
        Assert.Null(ReceiptQuantityPreview.Calculate(null,1m));
        Assert.Null(ReceiptQuantityPreview.Calculate(0m,1m));
        Assert.Null(ReceiptQuantityPreview.Calculate(-1m,1m));
        Assert.Null(ReceiptQuantityPreview.Calculate(0.0000001m,10m));
        Assert.Null(ReceiptQuantityPreview.Calculate(1m,0m));
        Assert.Null(ReceiptQuantityPreview.Calculate(0.000001m,0.1m));
        Assert.Null(ReceiptQuantityPreview.Calculate(1_000_000_000m,2m));
        Assert.Null(ReceiptQuantityPreview.Calculate(1_000_000_001m,0.1m));
        Assert.Null(ReceiptQuantityPreview.Calculate(1m,decimal.MaxValue));
    }
}
