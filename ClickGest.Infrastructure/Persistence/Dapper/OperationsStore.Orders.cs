using ClickGest.Shared.Inventory;
using ClickGest.Domain.Catalog;
using CollectionPayment = ClickGest.Domain.Collections.CollectionPaymentRules;
using ClickGest.Domain.CommercialDocuments;
using InventoryReceipt = ClickGest.Domain.Inventory.InventoryReceiptRules;
using ClickGest.Domain.Orders;
using DomainOrder = ClickGest.Domain.Orders.Order;
using DomainStockLot = ClickGest.Domain.Inventory.StockLot;
using static ClickGest.Domain.Common.CommercialRules;
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using ClickGest.Application.Features.Operations;
using ClickGest.Shared.Abstractions;
using Dapper;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed partial class OperationsStore
{
    public async Task<OrderPage> Orders(Guid tenant,int offset,int pageSize=50)
    {
        using var c=await factory.CreateConnectionAsync();var a=new {TenantId=tenant,Offset=offset,PageSize=pageSize};
        var rows=(await c.QueryAsync<OrderRow>(OrderFields+" WHERE o.tenant_id=@TenantId ORDER BY o.created_at DESC,o.id LIMIT @PageSize OFFSET @Offset",a)).ToArray();
        return new(rows,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.commercial_orders WHERE tenant_id=@TenantId",a));
    }
    public async Task<OrderDetails?> Order(Guid tenant,Guid id)
    {
        using var c=await factory.CreateConnectionAsync();var a=new {TenantId=tenant,Id=id};
        var order=await c.QuerySingleOrDefaultAsync<OrderRow>(OrderFields+" WHERE o.tenant_id=@TenantId AND o.id=@Id",a);
        if(order is null)return null;
        var lines=(await c.QueryAsync<OrderLine>(OrderLineFields+" WHERE tenant_id=@TenantId AND order_id=@Id ORDER BY id",a)).ToArray();
        var allocations=(await c.QueryAsync<OrderAllocation>("""
            SELECT a.line_id AS LineId,l.lot_code AS LotCode,l.expires_on::timestamp AS ExpiresOn,a.reserved AS Reserved
            FROM Management.order_lot_allocations a JOIN Management.stock_lots l ON l.id=a.lot_id AND l.tenant_id=a.tenant_id
            WHERE a.tenant_id=@TenantId AND a.line_id=ANY(@Ids) AND a.reserved>0 ORDER BY l.expires_on NULLS LAST,l.created_at,l.id
            """,new {TenantId=tenant,Ids=lines.Select(x=>x.Id).ToArray()})).ToArray();
        var names=await PartyNames(c,null,tenant,id);
        return new(order,lines,allocations,DeliveryReadiness(names));
    }
    private static readonly string[] DraftPermissions=["orders.read","orders.manage","clients.read","catalog.read"];
    private const string DraftFields="""
        SELECT d.id AS Id,b.full_name AS ClientName,jsonb_array_length(d.lines) AS LineCount,d.version AS Version,d.updated_at AS UpdatedAt
        FROM Management.commercial_order_drafts d LEFT JOIN Management.business_clients b ON b.tenant_id=d.tenant_id AND b.id=d.client_id
        """;
    private sealed record StoredDraft(Guid? ClientId,int Version,string Lines);
    private static async Task<StockProduct[]> StockByIds(IDbConnection c,Guid tenant,Guid[] ids)
        =>(await c.QueryAsync<StockProduct>(ProductFields+" WHERE p.tenant_id=@TenantId AND p.id=ANY(@Ids)"+ProductGroup,new {TenantId=tenant,Ids=ids})).ToArray();
    public async Task<PagedRows<OrderDraftRow>> OrderDrafts(Guid tenant,Guid actor,int offset,int size)
    {
        using var c=await factory.CreateConnectionAsync();
        var a=new {TenantId=tenant,Actor=actor,Offset=offset,Size=size};
        var rows=(await c.QueryAsync<OrderDraftRow>(DraftFields+" WHERE d.tenant_id=@TenantId AND d.actor_id=@Actor ORDER BY d.updated_at DESC,d.id LIMIT @Size OFFSET @Offset",a)).ToArray();
        var total=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.commercial_order_drafts WHERE tenant_id=@TenantId AND actor_id=@Actor",a);
        return new(rows,total);
    }
    private static Task<StoredDraft?> FindDraft(IDbConnection c,IDbTransaction? tx,Guid tenant,Guid actor,Guid id)
        =>c.QuerySingleOrDefaultAsync<StoredDraft>("SELECT client_id AS ClientId,version AS Version,lines::text AS Lines FROM Management.commercial_order_drafts WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id",new {TenantId=tenant,Actor=actor,Id=id},tx);
    public async Task<OrderDraftDetails?> OrderDraft(Guid tenant,Guid actor,Guid id)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var stored=await FindDraft(c,tx,tenant,actor,id);
        if(stored is null)return null;
        var row=await c.QuerySingleAsync<OrderDraftRow>(DraftFields+" WHERE d.tenant_id=@TenantId AND d.actor_id=@Actor AND d.id=@Id",new {TenantId=tenant,Actor=actor,Id=id},tx);
        var lines=JsonSerializer.Deserialize<OrderDraftLine[]>(stored.Lines)??[];
        var stock=(await c.QueryAsync<StockProduct>(ProductFields+" WHERE p.tenant_id=@TenantId AND p.id=ANY(@Ids)"+ProductGroup,new {TenantId=tenant,Ids=lines.Select(x=>x.Input.ProductId).Distinct().ToArray()},tx)).ToArray();
        tx.Commit();return new(row,stored.ClientId,lines,stock);
    }
    public Task<OperationResult> SaveOrderDraft(Guid tenant,Guid actor,SaveOrderDraftInput input)
        =>Write(tenant,actor,input.OperationId,"OrderDraftSave",input,DraftPermissions,async(c,tx)=>{
            if(!OperationCommandRules.ValidOrderDraft(input))return Bad("Borrador no válido.");
            var existing=await FindDraft(c,tx,tenant,actor,input.DraftId);
            if(existing is null&&input.Version!=0||existing is not null&&existing.Version!=input.Version)return Bad("El borrador ha cambiado. Vuelve a abrirlo antes de editar.",409);
            if(input.ClientId.HasValue&&!await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.business_clients WHERE tenant_id=@TenantId AND id=@ClientId AND is_active)",new {TenantId=tenant,input.ClientId},tx))return Bad("Cliente no disponible.");
            var lines=new List<OrderDraftLine>();
            foreach(var line in input.Lines)
            {
                if(line is null||!DomainOrder.ValidLine(line.Quantity,line.Discount,line.SurchargeRate))return Bad("Cantidad, descuento o recargo no válidos.");
                var item=await FindItem(c,tx,tenant,line.ProductId);
                if(item is null||!item.CanDraft)return Bad("Producto no disponible.");
                decimal factor=1,price=item.Price;var name=item.Name;
                if(line.PresentationId is Guid fid)
                {
                    var format=await FindFormat(c,tx,tenant,item.Id,fid);if(format is null)return Bad("Presentación no disponible.");
                    factor=format.Factor;price=format.Price;name+=" · "+format.Name;
                }
                if(!StockQuantity.Convert(line.Quantity,item.UnitCode,factor,line.PresentationId.HasValue).HasValue)return Bad(StockQuantity.Hint(item.UnitCode,line.PresentationId.HasValue));
                if(!LineAmount(line.Quantity,price))return Bad("Importe fuera de límites.");
                lines.Add(new(line,name,item.UnitCode,factor,price));
            }
            var a=new {TenantId=tenant,Actor=actor,Id=input.DraftId,input.ClientId,input.Version,Lines=JsonSerializer.Serialize(lines)};
            var changed=existing is null?
                await c.ExecuteAsync("INSERT INTO Management.commercial_order_drafts(tenant_id,id,actor_id,client_id,version,lines) VALUES(@TenantId,@Id,@Actor,@ClientId,1,CAST(@Lines AS jsonb)) ON CONFLICT DO NOTHING",a,tx):
                await c.ExecuteAsync("UPDATE Management.commercial_order_drafts SET client_id=@ClientId,lines=CAST(@Lines AS jsonb),version=version+1,updated_at=now() WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id AND version=@Version",a,tx);
            return changed==1?Ok(input.DraftId):Bad("El borrador ha cambiado. Vuelve a abrirlo.",409);
        });
    public Task<OperationResult> DeleteOrderDraft(Guid tenant,Guid actor,Guid id,OrderDraftActionInput input)
        =>Write(tenant,actor,input.OperationId,"OrderDraftDelete",new {id,input},DraftPermissions,async(c,tx)=>{
            var changed=await c.ExecuteAsync("DELETE FROM Management.commercial_order_drafts WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id AND version=@Version",new {TenantId=tenant,Actor=actor,Id=id,input.Version},tx);
            return changed==1?Ok(id):Bad("Borrador no disponible o modificado.",409);
        });
    public Task<OperationResult> ConfirmOrderDraft(Guid tenant,Guid actor,Guid id,OrderDraftActionInput input)
        =>Write(tenant,actor,input.OperationId,"OrderDraftConfirm",new {id,input},DraftPermissions,async(c,tx)=>{
            var draft=await FindDraft(c,tx,tenant,actor,id);
            if(draft is null||draft.Version!=input.Version)return Bad("Borrador no disponible o modificado.",409);
            if(draft.ClientId is not Guid client)return Bad("Selecciona un cliente.");
            var lines=JsonSerializer.Deserialize<OrderDraftLine[]>(draft.Lines)??[];
            var result=await ReserveOrder(c,tx,tenant,new CreateOrderInput(input.OperationId,client,lines.Select(x=>x.Input).ToArray()));
            if(result.Error is null)await c.ExecuteAsync("DELETE FROM Management.commercial_order_drafts WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id",new {TenantId=tenant,Actor=actor,Id=id},tx);
            return result;
        });
    public Task<OperationResult> DirectSale(Guid tenant,Guid actor,Guid id,DirectSaleInput input)
        =>Write(tenant,actor,input.OperationId,"DirectSale",new {id,input},DraftPermissions.Concat(DeliveryPermissions).Concat(CollectionPermissions).Distinct().ToArray(),async(c,tx)=>{
            if(!CollectionPayment.ValidMethod(input.Method,input.Reference))return Bad("Medio de cobro o referencia no válidos.");
            var draft=await FindDraft(c,tx,tenant,actor,id);
            if(draft is null||draft.Version!=input.Version)return Bad("Borrador no disponible o modificado.",409);
            if(!DomainOrder.ValidDirectSale(draft.ClientId,input.Anonymous,input.Reference))return Bad("Selecciona un cliente o confirma venta anónima con referencia del documento fiscal externo.");
            var client=draft.ClientId??Guid.Empty;
            var lines=JsonSerializer.Deserialize<OrderDraftLine[]>(draft.Lines)??[];
            var reserved=await ReserveOrder(c,tx,tenant,new CreateOrderInput(input.OperationId,client,lines.Select(x=>x.Input).ToArray()),input.Anonymous?input.Reference!.Trim():null);
            if(reserved.Id is not Guid orderId||reserved.Error is not null)return reserved;
            await SetOrderState(c,tx,tenant,orderId,"PREPARED");
            var orderLines=(await c.QueryAsync<OrderLine>(OrderLineFields+" WHERE tenant_id=@TenantId AND order_id=@Id",new {TenantId=tenant,Id=orderId},tx)).ToArray();
            var delivered=await DeliverCore(c,tx,tenant,actor,orderId,new DeliverInput(input.OperationId,orderLines.Select(l=>new DeliverLineInput(l.Id,l.Quantity)).ToArray()));
            if(delivered.Id is not Guid documentId||delivered.Error is not null)return delivered;
            var total=await c.ExecuteScalarAsync<decimal>("SELECT total FROM Management.commercial_documents WHERE tenant_id=@TenantId AND id=@Id",new {TenantId=tenant,Id=documentId},tx);
            if(total>0)
                await c.ExecuteAsync("""
                    INSERT INTO Management.commercial_collections(id,tenant_id,document_id,amount,method,reference,actor_id)
                    VALUES(@Id,@TenantId,@DocumentId,@Total,@Method,@Reference,@Actor)
                    """,new {Id=Guid.NewGuid(),TenantId=tenant,DocumentId=documentId,Total=total,input.Method,Reference=input.Reference?.Trim(),Actor=actor},tx);
            await c.ExecuteAsync("DELETE FROM Management.commercial_order_drafts WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id",new {TenantId=tenant,Actor=actor,Id=id},tx);
            return Ok(documentId);
        });
    public Task<OperationResult> CreateOrder(Guid tenant,Guid actor,CreateOrderInput input)=>Write(tenant,actor,input.OperationId,"OrderReserve",input,DraftPermissions,(c,tx)=>ReserveOrder(c,tx,tenant,input));
    private static async Task<OperationResult> ReserveOrder(IDbConnection c,IDbTransaction tx,Guid tenant,CreateOrderInput input,string? anonymousReference=null)
    {
        if(input.Lines is null||input.Lines.Length is <1 or >100)return Bad("Añade entre 1 y 100 líneas.");
        if(anonymousReference is null&&!await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.business_clients WHERE tenant_id=@TenantId AND id=@ClientId AND is_active)",new {TenantId=tenant,input.ClientId},tx))return Bad("Cliente no disponible.");
        var id=Guid.NewGuid();
        var date=await BusinessDate(c,tx);
        await c.ExecuteAsync("INSERT INTO Management.commercial_orders(id,tenant_id,client_id,status,external_document_reference) VALUES(@Id,@TenantId,@ClientId,'RESERVED',@Reference)",new {Id=id,TenantId=tenant,ClientId=anonymousReference is null?(Guid?)input.ClientId:null,Reference=anonymousReference},tx);
        foreach(var line in input.Lines)
        {
            if(line is null||!DomainOrder.ValidLine(line.Quantity,line.Discount,line.SurchargeRate,anonymousReference is not null))return Bad("Cantidad, descuento o recargo no válidos. La venta anónima no admite recargo de equivalencia.");
            var item=await FindItem(c,tx,tenant,line.ProductId);
            if(item is null||!item.CanSell||item.TaxRate is not decimal tax)return Bad("Producto sin unidad o impuesto válido.");
            decimal factor=1,price=item.Price;string? presentation=null;var unit=item.UnitCode;
            if(line.PresentationId is Guid fid)
            {
                var format=await FindFormat(c,tx,tenant,item.Id,fid);if(format is null)return Bad("Presentación no disponible.");
                factor=format.Factor;price=format.Price;presentation=format.Name;
            }
            var converted=StockQuantity.Convert(line.Quantity,unit,factor,line.PresentationId.HasValue);
            if(converted is not decimal qty)return Bad(StockQuantity.Hint(unit,line.PresentationId.HasValue)+" La equivalencia también debe ser válida para la unidad base.");
            if(!LineAmount(line.Quantity,price))return Bad("Importe fuera de límites.");
            var lineId=Guid.NewGuid();
            await c.ExecuteAsync("""
                INSERT INTO Management.commercial_order_lines(id,tenant_id,order_id,product_id,product_name,sku,category_name,unit_code,presentation_name,factor,quantity,price,discount,tax_rate,surcharge_rate)
                VALUES(@LineId,@TenantId,@OrderId,@ProductId,@Name,@Sku,@CategoryName,@Unit,@Presentation,@Factor,@Quantity,@Price,@Discount,@Tax,@SurchargeRate)
                """,new {LineId=lineId,TenantId=tenant,OrderId=id,ProductId=item.Id,item.Name,item.Sku,item.CategoryName,Unit=unit,Presentation=presentation,Factor=factor,line.Quantity,Price=price,line.Discount,Tax=tax,line.SurchargeRate},tx);
            var lots=(await c.QueryAsync<DomainStockLot>("SELECT id AS Id,lot_code AS LotCode,expires_on::timestamp AS ExpiresOn,on_hand AS OnHand,reserved AS Reserved,blocked AS Blocked FROM Management.stock_lots WHERE tenant_id=@TenantId AND product_id=@ProductId AND on_hand>reserved AND "+Eligible+" AND (NOT @RequiresLot OR lot_code<>'') AND (NOT @RequiresExpiry OR expires_on IS NOT NULL) ORDER BY expires_on NULLS LAST,created_at,id",new {TenantId=tenant,ProductId=item.Id,item.RequiresLot,item.RequiresExpiry},tx)).ToArray();
            foreach(var lot in lots)
            {
                var take=lot.Reservable(qty,unit,item.RequiresLot,item.RequiresExpiry,date);
                if(take<=0)continue;
                await c.ExecuteAsync("UPDATE Management.stock_lots SET reserved=reserved+@Take WHERE tenant_id=@TenantId AND id=@LotId; INSERT INTO Management.order_lot_allocations(tenant_id,line_id,lot_id,reserved) VALUES(@TenantId,@LineId,@LotId,@Take)",new {TenantId=tenant,LotId=lot.Id,LineId=lineId,Take=take},tx);
                qty-=take;if(qty==0)break;
            }
            if(qty!=0)return Bad("Existencias disponibles insuficientes para "+item.Name+".",409);
        }
        return Ok(id);
    }
    private static Task<string?> OrderState(IDbConnection c,IDbTransaction tx,Guid tenant,Guid id)=>c.ExecuteScalarAsync<string?>("SELECT status FROM Management.commercial_orders WHERE tenant_id=@TenantId AND id=@Id",new {TenantId=tenant,Id=id},tx);
    private static Task SetOrderState(IDbConnection c,IDbTransaction tx,Guid tenant,Guid id,string state)=>c.ExecuteAsync("UPDATE Management.commercial_orders SET status=@State WHERE tenant_id=@TenantId AND id=@Id",new {TenantId=tenant,Id=id,State=state},tx);
    public Task<OperationResult> Prepare(Guid tenant,Guid actor,Guid id,OrderActionInput input)=>Write(tenant,actor,input.OperationId,"OrderPrepare",new {id,input},OrderPermissions,async(c,tx)=>{
        if(!new DomainOrder(id,await OrderState(c,tx,tenant,id)).CanPrepare)return Bad("El pedido no está reservado.",409);
        if(await c.ExecuteScalarAsync<bool>("""
          SELECT EXISTS(SELECT 1 FROM Management.order_lot_allocations a JOIN Management.stock_lots l ON l.id=a.lot_id AND l.tenant_id=a.tenant_id
          JOIN Management.commercial_order_lines ol ON ol.id=a.line_id AND ol.tenant_id=a.tenant_id
          WHERE a.tenant_id=@TenantId AND ol.order_id=@Id AND a.reserved>0 AND (l.blocked OR l.expires_on<=(now() AT TIME ZONE 'Europe/Madrid')::date))
          """,new {TenantId=tenant,Id=id},tx))return Bad("Hay lotes reservados bloqueados o caducados. Cancela y rehace el pedido.",409);
        await SetOrderState(c,tx,tenant,id,"PREPARED");return Ok(id);
    });
    public Task<OperationResult> Cancel(Guid tenant,Guid actor,Guid id,OrderActionInput input)=>Write(tenant,actor,input.OperationId,"OrderCancel",new {id,input},OrderPermissions,async(c,tx)=>{
        if(!new DomainOrder(id,await OrderState(c,tx,tenant,id)).CanCancel)return Bad("No hay reservas pendientes.",409);
        await c.ExecuteAsync("""
            UPDATE Management.stock_lots l SET reserved=l.reserved-x.quantity FROM
            (SELECT a.lot_id,sum(a.reserved) AS quantity FROM Management.order_lot_allocations a JOIN Management.commercial_order_lines ol ON ol.id=a.line_id AND ol.tenant_id=a.tenant_id
             WHERE a.tenant_id=@TenantId AND ol.order_id=@Id GROUP BY a.lot_id) x
            WHERE l.tenant_id=@TenantId AND l.id=x.lot_id;
            UPDATE Management.order_lot_allocations a SET reserved=0 FROM Management.commercial_order_lines ol
            WHERE a.tenant_id=@TenantId AND ol.tenant_id=a.tenant_id AND ol.id=a.line_id AND ol.order_id=@Id
            """,new {TenantId=tenant,Id=id},tx);
        await SetOrderState(c,tx,tenant,id,"CANCELLED");return Ok(id);
    });
}
