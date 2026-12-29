using App.Shared.Models.Operations;
using App.Shared.Services;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class BusinessTimeAndLotStatusTests
{
    [Theory]
    [InlineData(2026,1,15,12,13)]
    [InlineData(2026,7,15,12,14)]
    [InlineData(2026,7,15,23,1)]
    public void MadridAppliesSeasonalOffset(int year,int month,int day,int hour,int expected)
    {
        var utc=new DateTimeOffset(year,month,day,hour,0,0,TimeSpan.Zero);
        Assert.Equal(expected,BusinessTime.ToLocal(utc).Hour);
        Assert.Equal(BusinessTime.ToLocal(utc),ClickGest.Shared.Time.BusinessTime.ToLocal(utc));
        if(hour==23) Assert.Equal(day+1,BusinessTime.ToLocal(utc).Day);
    }

    [Theory]
    [InlineData(1,23)]
    [InlineData(7,22)]
    public void InclusiveBusinessDateExpiresAtLocalMidnight(int month,int utcHour)
    {
        var date=new DateTime(2026,month,15);
        var instant=BusinessTime.EndExclusiveUtc(date);
        Assert.Equal(TimeSpan.Zero,instant.Offset);
        Assert.Equal(15,instant.Day);
        Assert.Equal(utcHour,instant.Hour);
        Assert.Equal(date,BusinessTime.LastValidDate(instant));
    }

    [Fact]
    public void LotStatesUseAuthoritativeAvailabilityAndControl()
    {
        var lot=new StockLot(Guid.NewGuid(),Guid.NewGuid(),"Producto","L01",new DateTime(2026,12,31),false,100,30,70,true,false,false,true);
        Assert.Equal("Disponible",LotStatusDisplay.Describe(lot).Label);
        Assert.Equal("Bloqueado",LotStatusDisplay.Describe(lot with {Blocked=true,Available=0}).Label);
        Assert.Equal("Caducado",LotStatusDisplay.Describe(lot with {IsExpired=true,Available=0}).Label);
        Assert.Equal("Control incompleto",LotStatusDisplay.Describe(lot with {ControlComplete=false,Available=0}).Label);
        Assert.Equal("Producto archivado",LotStatusDisplay.Describe(lot with {ProductActive=false,Available=0}).Label);
        Assert.Equal("Reservado",LotStatusDisplay.Describe(lot with {Reserved=100,Available=0}).Label);
        Assert.Equal("Agotado",LotStatusDisplay.Describe(lot with {OnHand=0,Reserved=0,Available=0}).Label);
        Assert.Equal("Próx. a caducar",LotStatusDisplay.Describe(lot with {IsExpiring=true}).Label);
        Assert.False(string.IsNullOrWhiteSpace(LotStatusDisplay.Describe(lot).Help));
    }
}
