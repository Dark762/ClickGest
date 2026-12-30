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
    public async Task<InventoryPage> Inventory(Guid tenant,string search,int offset)
    {
        using var c=await factory.CreateConnectionAsync();
        var a=new {TenantId=tenant,Search=search,Offset=offset};
        const string filter=" WHERE p.tenant_id=@TenantId AND (@Search='' OR strpos(lower(p.name),lower(@Search))>0 OR strpos(lower(coalesce(p.sku,'')),lower(@Search))>0)";
        var products=(await c.QueryAsync<StockProduct>(ProductFields+filter+ProductGroup+" ORDER BY p.name,p.id LIMIT 50 OFFSET @Offset",a)).ToArray();
        var lots=(await c.QueryAsync<StockLot>(LotFields+" "+LotSource+" WHERE l.tenant_id=@TenantId AND l.product_id=ANY(@Ids) ORDER BY p.name,l.expires_on NULLS LAST,l.created_at,l.id LIMIT 1000",new {TenantId=tenant,Ids=products.Select(p=>p.Id).ToArray()})).ToArray();
        var movements=(await c.QueryAsync<StockMovement>("""
            SELECT m.id AS Id,p.name AS ProductName,l.lot_code AS LotCode,m.kind AS Kind,m.quantity AS Quantity,m.reason AS Reason,m.created_at AS CreatedAt,l.expires_on::timestamp AS ExpiresOn
            FROM Management.stock_movements m JOIN Management.stock_lots l ON l.id=m.lot_id AND l.tenant_id=m.tenant_id
            JOIN Management.products p ON p.id=l.product_id AND p.tenant_id=l.tenant_id
            WHERE m.tenant_id=@TenantId AND p.id=ANY(@Ids) ORDER BY m.created_at DESC,m.id LIMIT 100
            """,new {TenantId=tenant,Ids=products.Select(p=>p.Id).ToArray()})).ToArray();
        var total=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products p"+filter,a);
        var warehouse=await c.ExecuteScalarAsync<string?>("SELECT name FROM Management.warehouses WHERE tenant_id=@TenantId",a);
        return new(warehouse??"Almacén principal",products,lots,movements,total);
    }
    private const string ProductSearch="(@Search='' OR strpos(lower(p.name),lower(@Search))>0 OR strpos(lower(coalesce(p.sku,'')),lower(@Search))>0)";
    private const string LotSearch="(@Search='' OR strpos(lower(p.name),lower(@Search))>0 OR strpos(lower(coalesce(p.sku,'')),lower(@Search))>0 OR strpos(lower(l.lot_code),lower(@Search))>0)";
    public async Task<StockPage> Stock(Guid tenant,string search,int offset,int pageSize)
    {
        using var c=await factory.CreateConnectionAsync();
        var a=new {TenantId=tenant,Search=search,Offset=offset,PageSize=pageSize};
        const string filter=" WHERE p.tenant_id=@TenantId AND "+ProductSearch;
        var rows=(await c.QueryAsync<StockProduct>(ProductFields+filter+ProductGroup+" ORDER BY p.name,p.id LIMIT @PageSize OFFSET @Offset",a)).ToArray();
        var total=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.products p"+filter,a);
        var warehouse=await c.ExecuteScalarAsync<string?>("SELECT name FROM Management.warehouses WHERE tenant_id=@TenantId",a);
        return new(warehouse??"Almacén principal",rows,total);
    }
    public async Task<PagedRows<StockLot>> Lots(Guid tenant,string search,int offset,int pageSize)
    {
        using var c=await factory.CreateConnectionAsync();
        var a=new {TenantId=tenant,Search=search,Offset=offset,PageSize=pageSize};
        const string source=" "+LotSource+" WHERE l.tenant_id=@TenantId AND "+LotSearch;
        var rows=(await c.QueryAsync<StockLot>(LotFields+source+" ORDER BY p.name,l.expires_on NULLS LAST,l.created_at,l.id LIMIT @PageSize OFFSET @Offset",a)).ToArray();
        return new(rows,await c.ExecuteScalarAsync<int>("SELECT count(*)::int"+source,a));
    }
    public async Task<PagedRows<StockMovement>> Movements(Guid tenant,string search,int offset,int pageSize)
    {
        using var c=await factory.CreateConnectionAsync();
        var a=new {TenantId=tenant,Search=search,Offset=offset,PageSize=pageSize};
        const string source=" FROM Management.stock_movements m JOIN Management.stock_lots l ON l.id=m.lot_id AND l.tenant_id=m.tenant_id JOIN Management.products p ON p.id=l.product_id AND p.tenant_id=l.tenant_id WHERE m.tenant_id=@TenantId AND "+LotSearch;
        var rows=(await c.QueryAsync<StockMovement>("SELECT m.id AS Id,p.name AS ProductName,l.lot_code AS LotCode,m.kind AS Kind,m.quantity AS Quantity,m.reason AS Reason,m.created_at AS CreatedAt,l.expires_on::timestamp AS ExpiresOn"+source+" ORDER BY m.created_at DESC,m.id LIMIT @PageSize OFFSET @Offset",a)).ToArray();
        return new(rows,await c.ExecuteScalarAsync<int>("SELECT count(*)::int"+source,a));
    }
    public async Task<OperationOptions> Options(Guid tenant,bool suppliers,string search,int offset)
    {
        using var c=await factory.CreateConnectionAsync();
        var a=new {TenantId=tenant,Search=search,Offset=offset};
        var products=(await c.QueryAsync<OperationProduct>("""
            SELECT p.id AS Id,p.name AS Name,p.unit_code AS UnitCode,p.base_price AS Price,p.tax_percentage AS TaxRate,
                coalesce(s.requires_lot,false) AS RequiresLot,coalesce(s.requires_expiry,false) AS RequiresExpiry,p.sku AS Sku,0::numeric AS OnHand,0::numeric AS Reserved,0::numeric AS Available
            FROM Management.products p LEFT JOIN Management.inventory_settings s ON s.tenant_id=p.tenant_id AND s.product_id=p.id
            WHERE p.tenant_id=@TenantId AND p.is_active AND p.unit_code IS NOT NULL AND (@Search='' OR strpos(lower(p.name),lower(@Search))>0 OR strpos(lower(coalesce(p.sku,'')),lower(@Search))>0)
            ORDER BY p.name,p.id LIMIT 101 OFFSET @Offset
            """,a)).ToArray();
        var hasMore=products.Length>100;
        if(hasMore)products=products[..100];
        if(!suppliers&&products.Length>0)
        {
            var stock=(await StockByIds(c,tenant,products.Select(x=>x.Id).ToArray())).ToDictionary(x=>x.Id);
            products=products.Select(p=>stock.TryGetValue(p.Id,out var balance)?p with {OnHand=balance.OnHand,Reserved=balance.Reserved,Available=balance.Available}:p).ToArray();
        }
        var formats=(await c.QueryAsync<OperationPresentation>("""
            SELECT id AS Id,product_id AS ProductId,name AS Name,base_quantity AS Factor,price AS Price FROM Management.product_presentations
            WHERE tenant_id=@TenantId AND product_id=ANY(@Ids) AND is_active ORDER BY name,id
            """,new {TenantId=tenant,Ids=products.Select(x=>x.Id).ToArray()})).ToArray();
        var parties=(await c.QueryAsync<OperationOption>(suppliers?
            "SELECT id AS Id,company_name AS Name FROM Management.suppliers WHERE tenant_id=@TenantId AND is_active ORDER BY company_name,id LIMIT 1000":
            "SELECT id AS Id,full_name AS Name FROM Management.business_clients WHERE tenant_id=@TenantId AND is_active ORDER BY full_name,id LIMIT 1000",a)).ToArray();
        return new(products,formats,parties,hasMore);
    }
    public Task<OperationResult> Configure(Guid tenant,Guid actor,StockSettingsInput input)=>Write(tenant,actor,input.OperationId,"InventorySettings",input,InventoryPermissions,async(c,tx)=>{
        var item=await FindItem(c,tx,tenant,input.ProductId);
        if(item is null)return Bad("Producto no disponible.",404);
        if(input.MinimumAvailable is decimal minimum&&(!InventoryReceipt.ValidMinimum(minimum,item.UnitCode)))return Bad("El stock mínimo debe respetar la unidad base del producto.");
        if(await c.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM Management.stock_lots WHERE tenant_id=@TenantId AND product_id=@ProductId AND on_hand>0
                AND ((@RequiresLot AND lot_code='') OR (@RequiresExpiry AND expires_on IS NULL)))
            """,new {TenantId=tenant,input.ProductId,input.RequiresLot,input.RequiresExpiry},tx))return Bad("Regulariza las existencias sin lote o caducidad antes de activar el control.",409);
        await c.ExecuteAsync("""
            INSERT INTO Management.inventory_settings(tenant_id,product_id,requires_lot,requires_expiry,minimum_available)
            VALUES(@TenantId,@ProductId,@RequiresLot,@RequiresExpiry,coalesce(@MinimumAvailable,0))
            ON CONFLICT(tenant_id,product_id) DO UPDATE SET requires_lot=excluded.requires_lot,requires_expiry=excluded.requires_expiry,minimum_available=coalesce(@MinimumAvailable,Management.inventory_settings.minimum_available)
            """,new {TenantId=tenant,input.ProductId,input.RequiresLot,input.RequiresExpiry,input.MinimumAvailable},tx);
        return Ok(input.ProductId);
    });
    private static readonly string[] ReceiptPermissions=["inventory.read","inventory.manage","suppliers.read","catalog.read"];
    private static Task<string?> SupplierName(IDbConnection c,IDbTransaction tx,Guid tenant,Guid supplier)
        =>c.QuerySingleOrDefaultAsync<string>("SELECT company_name FROM Management.suppliers WHERE tenant_id=@TenantId AND id=@SupplierId AND is_active",new {TenantId=tenant,SupplierId=supplier},tx);
    private static async Task<(ReceiptLine? Line,string? Error)> ValidateReceiptLine(IDbConnection c,IDbTransaction tx,Guid tenant,ReceiptLineInput input,DateOnly date)
    {
        if(input is null||!InventoryReceipt.ValidLine(input.Quantity,input.LotCode))return (null,"Cantidad o lote no válidos.");
        var item=await FindItem(c,tx,tenant,input.ProductId);
        if(item is null||!item.CanReceive)return (null,"Producto activo con unidad necesaria.");
        var code=input.LotCode?.Trim()??"";
        if(InventoryReceipt.LotError(code,input.ExpiresOn,item.RequiresLot,item.RequiresExpiry,date) is string lotError)return (null,lotError);
        decimal factor=1;string? presentation=null;
        if(input.PresentationId is Guid fid)
        {
            var format=await FindFormat(c,tx,tenant,item.Id,fid);if(format is null)return (null,"Presentación no disponible.");
            factor=format.Factor;presentation=format.Name;
        }
        var converted=StockQuantity.Convert(input.Quantity,item.UnitCode,factor,input.PresentationId.HasValue);
        if(converted is not decimal qty)return (null,StockQuantity.Hint(item.UnitCode,input.PresentationId.HasValue)+" La equivalencia también debe ser válida para la unidad base.");
        return (new ReceiptLine(input with {LotCode=code},item.Name,item.UnitCode,presentation,factor,qty),null);
    }
    private static async Task<Guid> ApplyReceiptLine(IDbConnection c,IDbTransaction tx,Guid tenant,Guid actor,Guid supplier,Guid referenceId,string? reference,ReceiptLine line)
    {
        var lot=await c.ExecuteScalarAsync<Guid>("""
            INSERT INTO Management.stock_lots(tenant_id,product_id,lot_code,expires_on,on_hand)
            VALUES(@TenantId,@ProductId,@Code,CAST(@Expires AS date),@Qty)
            ON CONFLICT(tenant_id,product_id,lot_code,expires_on) DO UPDATE SET on_hand=stock_lots.on_hand+excluded.on_hand
            RETURNING id
            """,new {TenantId=tenant,line.Input.ProductId,Code=line.Input.LotCode??"",Expires=line.Input.ExpiresOn?.ToDateTime(TimeOnly.MinValue),Qty=line.BaseQuantity},tx);
        await Move(c,tx,tenant,actor,lot,line.BaseQuantity,"RECEIPT","Recepción"+(string.IsNullOrWhiteSpace(reference)?"":": "+reference.Trim()),supplier,referenceId);
        return lot;
    }
    // Endpoint histórico de una línea: conserva su contrato y el identificador de lote devuelto.
    public Task<OperationResult> Receive(Guid tenant,Guid actor,ReceiveInput input)=>Write(tenant,actor,input.OperationId,"StockReceipt",input,ReceiptPermissions,async(c,tx)=>{
        if(!Optional(input.Reference,180))return Bad("Referencia no válida.");
        if(await SupplierName(c,tx,tenant,input.SupplierId) is null)return Bad("Proveedor no disponible.");
        var (line,error)=await ValidateReceiptLine(c,tx,tenant,new ReceiptLineInput(input.ProductId,input.PresentationId,input.Quantity,input.LotCode,input.ExpiresOn),DateOnly.FromDateTime(await BusinessDate(c,tx)));
        if(line is null)return Bad(error??"Línea no válida.");
        return Ok(await ApplyReceiptLine(c,tx,tenant,actor,input.SupplierId,input.OperationId,input.Reference,line));
    });

    private const string ReceiptFields="""
        SELECT id AS Id,supplier_name AS SupplierName,reference AS Reference,status AS Status,
            jsonb_array_length(lines) AS LineCount,version AS Version,updated_at AS UpdatedAt,confirmed_at AS ConfirmedAt
        FROM Management.inventory_receipts
        """;
    private const string ReceiptVisibility=" WHERE tenant_id=@TenantId AND (status='CONFIRMED' OR actor_id=@Actor)";
    private sealed record StoredReceipt(Guid? SupplierId,int Version,string Status,string Lines,bool AllowRepeatedReference);
    public async Task<PagedRows<InventoryReceiptRow>> Receipts(Guid tenant,Guid actor,string search,int offset,int size)
    {
        using var c=await factory.CreateConnectionAsync();
        var a=new {TenantId=tenant,Actor=actor,Search=search,Offset=offset,Size=size};
        const string filter=ReceiptVisibility+" AND (@Search='' OR strpos(lower(coalesce(supplier_name,'')),lower(@Search))>0 OR strpos(lower(coalesce(reference,'')),lower(@Search))>0)";
        var rows=(await c.QueryAsync<InventoryReceiptRow>(ReceiptFields+filter+" ORDER BY updated_at DESC,id LIMIT @Size OFFSET @Offset",a)).ToArray();
        return new(rows,await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.inventory_receipts"+filter,a));
    }
    public async Task<InventoryReceiptDetails?> ReceiptDetails(Guid tenant,Guid actor,Guid id)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var a=new {TenantId=tenant,Actor=actor,Id=id};
        var stored=await c.QuerySingleOrDefaultAsync<StoredReceipt>("SELECT supplier_id AS SupplierId,version AS Version,status AS Status,lines::text AS Lines,allow_repeated_reference AS AllowRepeatedReference FROM Management.inventory_receipts"+ReceiptVisibility+" AND id=@Id",a,tx);
        if(stored is null)return null;
        var row=await c.QuerySingleAsync<InventoryReceiptRow>(ReceiptFields+ReceiptVisibility+" AND id=@Id",a,tx);
        tx.Commit();return new(row,stored.SupplierId,JsonSerializer.Deserialize<ReceiptLine[]>(stored.Lines)??[],stored.AllowRepeatedReference);
    }
    public Task<OperationResult> SaveReceipt(Guid tenant,Guid actor,ReceiptInput input,bool confirm)
        =>Write(tenant,actor,input.OperationId,confirm?"ReceiptConfirm":"ReceiptDraftSave",input,ReceiptPermissions,async(c,tx)=>{
            if(!OperationCommandRules.ValidReceiptDraft(input))
                return Bad("Recepción no válida; máximo 100 líneas y 180 caracteres de referencia.");
            var key=new {TenantId=tenant,Actor=actor,Id=input.ReceiptId,input.Version};
            var current=await c.QuerySingleOrDefaultAsync<StoredReceipt>("SELECT supplier_id AS SupplierId,version AS Version,status AS Status,lines::text AS Lines,allow_repeated_reference AS AllowRepeatedReference FROM Management.inventory_receipts WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id",key,tx);
            if(!InventoryReceipt.CanEdit(current?.Version,current?.Status,input.Version))
                return Bad("La recepción ya se confirmó o cambió en otra sesión. Vuelve a abrirla.",409);
            // Reject reuse of an identifier belonging to another user before any movements.
            if(current is null&&await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.inventory_receipts WHERE tenant_id=@TenantId AND id=@Id)",key,tx))
                return Bad("Recepción no disponible.",409);
            if(confirm&&!InventoryReceipt.CanConfirm(input.SupplierId,input.Lines.Length))return Bad("Selecciona un proveedor y añade al menos un producto.");
            string? supplierName=null;
            if(input.SupplierId is Guid supplier)
            {
                supplierName=await SupplierName(c,tx,tenant,supplier);
                if(supplierName is null)return Bad("Proveedor no disponible.");
            }
            var reference=string.IsNullOrWhiteSpace(input.Reference)?null:input.Reference.Trim();
            if(confirm&&reference is not null&&!input.AllowRepeatedReference&&await c.ExecuteScalarAsync<bool>("""
                SELECT EXISTS(SELECT 1 FROM Management.inventory_receipts WHERE tenant_id=@TenantId AND supplier_id=@SupplierId
                    AND status='CONFIRMED' AND lower(btrim(reference))=lower(@Reference))
                """,new {TenantId=tenant,input.SupplierId,Reference=reference},tx))
                return Bad("Ya hay una recepción de este proveedor con esa referencia. Si es otra entrega parcial, marca la opción correspondiente.",409);
            var lines=new List<ReceiptLine>();
            var date=DateOnly.FromDateTime(await BusinessDate(c,tx));
            for(var i=0;i<input.Lines.Length;i++)
            {
                var (line,error)=await ValidateReceiptLine(c,tx,tenant,input.Lines[i],date);
                if(line is null)return Bad($"Línea {i+1}: {error}");
                lines.Add(line);
            }
            // Validate every line before moving stock. The common Write transaction commits all or rolls back all.
            if(confirm&&input.SupplierId is Guid supplierId)
                for(var i=0;i<lines.Count;i++)
                    lines[i]=lines[i] with {LotId=await ApplyReceiptLine(c,tx,tenant,actor,supplierId,input.ReceiptId,reference,lines[i])};
            var a=new {key.TenantId,key.Actor,key.Id,key.Version,input.SupplierId,SupplierName=supplierName,Reference=reference,Lines=JsonSerializer.Serialize(lines),Status=confirm?"CONFIRMED":"DRAFT",Confirm=confirm,input.AllowRepeatedReference};
            var changed=current is null?
                await c.ExecuteAsync("""
                    INSERT INTO Management.inventory_receipts(tenant_id,id,actor_id,supplier_id,supplier_name,reference,status,version,lines,allow_repeated_reference,confirmed_at)
                    VALUES(@TenantId,@Id,@Actor,@SupplierId,@SupplierName,@Reference,@Status,1,CAST(@Lines AS jsonb),@AllowRepeatedReference,CASE WHEN @Confirm THEN now() END)
                    ON CONFLICT DO NOTHING
                    """,a,tx):
                await c.ExecuteAsync("""
                    UPDATE Management.inventory_receipts SET supplier_id=@SupplierId,supplier_name=@SupplierName,reference=@Reference,status=@Status,
                    version=version+1,lines=CAST(@Lines AS jsonb),allow_repeated_reference=@AllowRepeatedReference,updated_at=now(),confirmed_at=CASE WHEN @Confirm THEN now() END
                    WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id AND version=@Version AND status='DRAFT'
                    """,a,tx);
            return changed==1?Ok(input.ReceiptId):Bad("La recepción ha cambiado. Vuelve a abrirla.",409);
        });
    public Task<OperationResult> DeleteReceipt(Guid tenant,Guid actor,Guid id,OrderDraftActionInput input)
        =>Write(tenant,actor,input.OperationId,"ReceiptDraftDelete",new {id,input},ReceiptPermissions,async(c,tx)=>{
            var changed=await c.ExecuteAsync("DELETE FROM Management.inventory_receipts WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id AND status='DRAFT' AND version=@Version",new {TenantId=tenant,Actor=actor,Id=id,input.Version},tx);
            return changed==1?Ok(id):Bad("Borrador no disponible o modificado.",409);
        });
    public Task<OperationResult> Adjust(Guid tenant,Guid actor,AdjustInput input)=>Write(tenant,actor,input.OperationId,"StockAdjustment",input,InventoryPermissions,async(c,tx)=>{
        if(!InventoryReceipt.ValidAdjustment(input.Quantity,input.Reason))return Bad("Introduce una cantidad distinta de cero y un motivo.");
        var unit=await c.QuerySingleOrDefaultAsync<string?>("SELECT p.unit_code FROM Management.stock_lots l JOIN Management.products p ON p.tenant_id=l.tenant_id AND p.id=l.product_id WHERE l.tenant_id=@TenantId AND l.id=@LotId",new {TenantId=tenant,input.LotId},tx);
        if(unit is null)return Bad("Lote no disponible o sin unidad de medida.",409);
        if(!StockQuantity.Valid(Math.Abs(input.Quantity),unit))return Bad(StockQuantity.Hint(unit));
        var updated=await c.ExecuteAsync("UPDATE Management.stock_lots SET on_hand=on_hand+@Quantity WHERE tenant_id=@TenantId AND id=@LotId AND on_hand+@Quantity>=reserved",new {TenantId=tenant,input.LotId,input.Quantity},tx);
        if(updated!=1)return Bad("Lote no disponible o ajuste invade existencias reservadas.",409);
        await Move(c,tx,tenant,actor,input.LotId,input.Quantity,"ADJUSTMENT",input.Reason!.Trim(),reference:input.OperationId);
        return Ok(input.LotId);
    });
    public Task<OperationResult> Block(Guid tenant,Guid actor,BlockLotInput input)=>Write(tenant,actor,input.OperationId,"StockLotState",input,InventoryPermissions,async(c,tx)=>{
        if(!Text(input.Reason,250))return Bad("Introduce un motivo.");
        var changed=await c.ExecuteAsync("UPDATE Management.stock_lots SET blocked=@Blocked WHERE tenant_id=@TenantId AND id=@LotId AND (NOT @Blocked OR reserved=0)",new {TenantId=tenant,input.LotId,input.Blocked},tx);
        if(changed!=1)return Bad("No se puede bloquear un lote reservado o inexistente.",409);
        await c.ExecuteAsync("INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id,new_values) VALUES(@TenantId,@Actor,'UPDATE','StockLot',@LotId,jsonb_build_object('Blocked',@Blocked,'Reason',@Reason))",new {TenantId=tenant,Actor=actor,input.LotId,input.Blocked,Reason=input.Reason!.Trim()},tx);
        return Ok(input.LotId);
    });
}
