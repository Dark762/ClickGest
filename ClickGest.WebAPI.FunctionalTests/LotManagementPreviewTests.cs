using App.Shared.Models.Operations;
using App.Shared.Services;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public class LotManagementPreviewTests
{
    private static StockLot Lot()=>new(Guid.NewGuid(),Guid.NewGuid(),"Producto","L-1",null,false,50m,10m,40m,true,false,false,true,"unit");

    [Fact]
    public void EntryAndExitRespectPhysicalStockAndReservations()
    {
        var lot=Lot();
        var entry=LotManagementPreview.Evaluate(lot,true,5m);
        Assert.True(entry.Valid);
        Assert.Equal(5m,entry.Delta);
        Assert.Equal(55m,entry.OnHandAfter);
        Assert.Equal(45m,entry.AvailableAfter);
        var exit=LotManagementPreview.Evaluate(lot,false,40m);
        Assert.True(exit.Valid);
        Assert.Equal(-40m,exit.Delta);
        Assert.Equal(10m,exit.OnHandAfter);
        Assert.Equal(0m,exit.AvailableAfter);
        Assert.False(LotManagementPreview.Evaluate(lot,false,41m).Valid);
        Assert.False(LotManagementPreview.Evaluate(lot,true,0.9m).Valid);
        Assert.True(LotManagementPreview.Evaluate(lot with { UnitCode="l" },true,0.850m).Valid);
        Assert.False(LotManagementPreview.Evaluate(lot with { UnitCode="l" },true,0.8501m).Valid);
        Assert.Equal(9m,LotManagementPreview.AvailableFor(lot with { Reserved=0m },9.999996m,false));
    }

    [Fact]
    public void RejectsInvalidQuantitiesAndReasons()
    {
        var lot=Lot();
        Assert.False(LotManagementPreview.Evaluate(lot,null,5m).Valid);
        foreach(var q in new decimal?[]{null,0m,-1m,1_000_000_001m,0.1234567m})
            Assert.False(LotManagementPreview.Evaluate(lot,true,q).Valid);
        Assert.True(LotManagementPreview.ValidReason("Recuento físico"));
        Assert.False(LotManagementPreview.ValidReason(" "));
        Assert.False(LotManagementPreview.ValidReason(new string('a',251)));
        Assert.False(LotManagementPreview.ValidReason("a\0b"));
    }

    [Fact]
    public void AvailabilityDoesNotBypassLotControls()
    {
        foreach(var lot in new[]{Lot() with { Blocked=true },Lot() with { IsExpired=true },Lot() with { ProductActive=false },Lot() with { ControlComplete=false }})
        {
            var preview=LotManagementPreview.Evaluate(lot,true,5m);
            Assert.True(preview.Valid);
            Assert.Equal(55m,preview.OnHandAfter);
            Assert.Equal(0m,preview.AvailableAfter);
        }
        Assert.Equal(0m,LotManagementPreview.AvailableFor(Lot(),50m,true));
        Assert.Equal(40m,LotManagementPreview.AvailableFor(Lot() with { Blocked=true },50m,false));
        Assert.Equal(0m,LotManagementPreview.AvailableFor(Lot() with { Blocked=true,IsExpired=true },50m,false));
    }

    [Fact]
    public void BlockingRequiresNoReservationsButUnblockingIsAllowed()
    {
        Assert.False(LotManagementPreview.CanChangeBlock(Lot()));
        Assert.True(LotManagementPreview.CanChangeBlock(Lot() with { Reserved=0m }));
        Assert.True(LotManagementPreview.CanChangeBlock(Lot() with { Blocked=true }));
    }
}
