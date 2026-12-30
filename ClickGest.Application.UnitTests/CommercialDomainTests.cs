using ClickGest.Domain.Catalog;
using ClickGest.Domain.Collections;
using ClickGest.Domain.CommercialDocuments;
using ClickGest.Domain.Inventory;
using ClickGest.Domain.Orders;
using ClickGest.Domain.Parties;
using ClickGest.Domain.Subscriptions;
using ClickGest.Application.Features.Operations;
using Xunit;
using DomainLot=ClickGest.Domain.Inventory.StockLot;
using DomainOrder=ClickGest.Domain.Orders.Order;

namespace ClickGest.Application.UnitTests;

public class CommercialDomainTests
{
    [Fact]
    public void Lot_reservation_obeys_stock_units_expiry_and_controls()
    {
        var date=new DateTime(2026,12,29);
        var lot=new DomainLot(Guid.NewGuid(),"L1",date.AddDays(1),50.9m,15m,false);
        Assert.Equal(35m,lot.Reservable(40m,"unit",true,true,date));
        Assert.Equal(35.9m,lot.Reservable(40m,"l",true,true,date));
        Assert.Equal(20m,lot.Reservable(20m,"unit",true,true,date));
        Assert.Equal(0m,(lot with {Blocked=true}).Reservable(20m,"unit",true,true,date));
        Assert.Equal(0m,(lot with {ExpiresOn=date}).Reservable(20m,"unit",true,true,date));
        Assert.Equal(0m,(lot with {LotCode=""}).Reservable(20m,"unit",true,true,date));
        Assert.Equal(0m,(lot with {ExpiresOn=null}).Reservable(20m,"unit",true,true,date));
        Assert.Equal(0m,(lot with {Reserved=51m}).Reservable(20m,"unit",true,true,date));
    }
    [Theory]
    [InlineData("RESERVED",true,true,false)]
    [InlineData("PREPARED",false,true,true)]
    [InlineData("PARTIAL",false,true,true)]
    [InlineData("DELIVERED",false,false,false)]
    [InlineData("CANCELLED",false,false,false)]
    [InlineData(null,false,false,false)]
    public void Order_state_machine_fails_closed(string? state,bool prepare,bool cancel,bool deliver)
    {
        var order=new DomainOrder(Guid.NewGuid(),state);
        Assert.Equal(prepare,order.CanPrepare);
        Assert.Equal(cancel,order.CanCancel);
        Assert.Equal(deliver,order.CanDeliver);
        Assert.Equal("PARTIAL",DomainOrder.DeliveryState(true));
        Assert.Equal("DELIVERED",DomainOrder.DeliveryState(false));
    }
    [Fact]
    public void Partial_deliveries_reconcile_with_full_delivery_and_reversal()
    {
        // Cumulative rounding avoids pennies lost or gained on separate deliveries.
        var first=CommercialAmounts.ForDelivery(0,1,1.01m,13m,21m,5.2m);
        var second=CommercialAmounts.ForDelivery(1,2,1.01m,13m,21m,5.2m);
        var all=CommercialAmounts.ForQuantity(3,1.01m,13m,21m,5.2m);
        Assert.Equal(all.Total,first.Total+second.Total);
        Assert.Equal(all.Net,first.Net+second.Net);
        Assert.Equal(all.Tax,first.Tax+second.Tax);
        Assert.Equal(all.Surcharge,first.Surcharge+second.Surcharge);
        Assert.Equal(-all.Total,all.Reverse().Total);
        Assert.Equal(1.01m,CommercialAmounts.RoundMoney(1.005m));
        var progress=new OrderLineProgress(Guid.NewGuid(),3,1);
        Assert.True(progress.CanDeliver(2));
        Assert.False(progress.CanDeliver(3));
        Assert.False(progress.CanDeliver(0));
    }
    [Fact]
    public void Payment_and_return_invariants()
    {
        var doc=new CommercialDocument(Guid.NewGuid(),121,40,false);
        Assert.Equal(81m,doc.Pending);
        Assert.True(doc.CanCollect(81));
        Assert.False(doc.CanCollect(81.01m));
        Assert.False(doc.CanCollect(0));
        Assert.False(doc.CanReturn);
        Assert.True((doc with {Collected=0}).CanReturn);
        Assert.False((doc with {Returned=true}).CanCollect(1));
        Assert.Equal(0m,(doc with {Returned=true}).Pending);
        Assert.False((doc with {Returned=true,Collected=0}).CanReturn);
        Assert.True(CollectionPaymentRules.Valid(1,"CASH",null));
        Assert.False(CollectionPaymentRules.Valid(1,"INVALID",null));
        Assert.False(CollectionPaymentRules.Valid(1.001m,"CASH",null));
        Assert.Equal("DEV",CommercialDocument.Series(true,true));
        Assert.Equal("VTA",CommercialDocument.Series(false,true));
        Assert.Equal("ALB",CommercialDocument.Series(false,false));
    }
    [Fact]
    public void Receipt_controls_and_draft_revisions_are_independent()
    {
        var date=new DateOnly(2026,12,29);
        Assert.Null(InventoryReceiptRules.LotError("",null,false,false,date));
        Assert.NotNull(InventoryReceiptRules.LotError("",date.AddDays(1),true,false,date));
        Assert.NotNull(InventoryReceiptRules.LotError("L1",null,false,true,date));
        Assert.NotNull(InventoryReceiptRules.LotError("L1",date,false,false,date));
        Assert.Null(InventoryReceiptRules.LotError("L1",date.AddDays(1),true,true,date));
        Assert.True(InventoryReceiptRules.CanEdit(null,null,0));
        Assert.False(InventoryReceiptRules.CanEdit(null,null,1));
        Assert.True(InventoryReceiptRules.CanEdit(2,"DRAFT",2));
        Assert.False(InventoryReceiptRules.CanEdit(2,"CONFIRMED",2));
        Assert.False(InventoryReceiptRules.CanEdit(2,"DRAFT",1));
        Assert.False(InventoryReceiptRules.ValidAdjustment(0,"motivo"));
        Assert.False(InventoryReceiptRules.ValidMinimum(0.5m,"unit"));
        Assert.True(InventoryReceiptRules.ValidMinimum(0.5m,"l"));
    }
    [Fact]
    public void Product_party_and_commercial_identity_rules_keep_existing_contracts()
    {
        Assert.True(Product.ValidDefinition("P",null,null,"unit",2,4.5m));
        Assert.False(Product.ValidDefinition("P",null,null,"unit",2,4.555m));
        Assert.False(Product.ValidDefinition("P",null,Guid.Empty,"unit",2,21));
        var product=new Product(Guid.NewGuid(),"P",null,null,"unit",2,null,true,false,false);
        Assert.True(product.CanDraft);
        Assert.False(product.CanSell);
        Assert.True((product with {TaxRate=21}).CanSell);
        Assert.False((product with {IsActive=false,TaxRate=21}).CanSell);
        Assert.True(new PartyDetails("Nombre",null,null,null,null,null,null).IsValid);
        Assert.False(new PartyDetails("Nombre","NIF",null,null,null,null,null).IsValid);
        Assert.Empty(new DocumentParty(null,null,null).MissingReceiverData(true,"EXT-1"));
        Assert.Equal(3,new DocumentParty(null,null,null).MissingReceiverData(true,null).Length);
        Assert.False(DomainOrder.ValidDirectSale(Guid.NewGuid(),true,"EXT-1"));
        Assert.True(DomainOrder.ValidDirectSale(null,true,"EXT-1"));
        Assert.False(DomainOrder.ValidLine(1,0,1,true));
    }
    [Fact]
    public void Application_validates_command_shape_without_sql()
    {
        var id=Guid.NewGuid();
        Assert.True(OperationCommandRules.ValidDelivery(new(id,[new(id,1)])));
        Assert.False(OperationCommandRules.ValidDelivery(new(id,[new(id,1),new(id,1)])));
        Assert.False(OperationCommandRules.ValidDelivery(new(id,[])));
        Assert.True(OperationCommandRules.ValidOrderDraft(new(id,id,0,null,[])));
        Assert.False(OperationCommandRules.ValidOrderDraft(new(id,Guid.Empty,0,null,[])));
        Assert.True(OperationCommandRules.ValidReceiptDraft(new(id,id,0,null,null,[])));
    }
    [Fact]
    public void Plan_capacity_preserves_existing_limit_semantics()
    {
        Assert.True(new PlanCapacity(2).CanAddProducts(1,1));
        Assert.False(new PlanCapacity(2).CanAddProducts(2,1));
        Assert.True(new PlanCapacity(0).CanAddProducts(100,100));
        Assert.False(new PlanCapacity(null).CanAddProducts(0,1));
        Assert.False(new PlanCapacity(-1).CanAddProducts(0,1));
        Assert.False(new PlanCapacity(2).HasLegacySeat(2));
        Assert.True(new PlanCapacity(0).HasLegacySeat(100));
        Assert.True(new PlanCapacity(-1).HasLegacySeat(100));
        Assert.False(new PlanCapacity(null).HasLegacySeat(0));
    }


    [Fact]
    public void Partial_returns_allocate_original_cents_without_drift()
    {
        var original=new CommercialAmounts(10m,1m,0.14m);
        var first=original.ForReturn(4,0,1);
        var second=original.ForReturn(4,1,3);
        Assert.Equal(2.79m,first.Total);
        Assert.Equal(original.Total,first.Total+second.Total);
        Assert.Equal(original.Surcharge,first.Surcharge+second.Surcharge);
        Assert.Throws<ArgumentOutOfRangeException>(()=>original.ForReturn(4,3,2));
    }
}
