using ClickGest.Shared.Inventory;
using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using ClickGest.Application.Features.Operations;
using ClickGest.Shared.Abstractions;
using Dapper;

namespace ClickGest.Infrastructure.Persistence.Dapper;

public sealed class OperationsStore(IDbConnectionFactory factory) : IOperationsStore
{
    private const string Today = "(now() AT TIME ZONE 'Europe/Madrid')::date";
    private const string Eligible = "NOT blocked AND (expires_on IS NULL OR expires_on>"+Today+")";
    // SQL availability mirrors the shared per-unit policy; never rewrite or round stored balances.
    private static readonly string ReservableSql="CASE "+string.Join(" ",StockQuantity.Units.GroupBy(x=>StockQuantity.Precision(x.Code)).Select(g=>$"WHEN p.unit_code IN ({string.Join(",",g.Select(x=>$"'{x.Code}'"))}) THEN trunc(l.on_hand-l.reserved,{g.Key})"))+" ELSE 0 END";
    private static readonly string LotFields = """
        SELECT l.id AS Id,l.product_id AS ProductId,p.name AS ProductName,l.lot_code AS LotCode,l.expires_on::timestamp AS ExpiresOn,l.blocked AS Blocked,l.on_hand AS OnHand,l.reserved AS Reserved,
          CASE WHEN coalesce(p.is_active,false) AND NOT l.blocked AND (l.expires_on IS NULL OR l.expires_on>(now() AT TIME ZONE 'Europe/Madrid')::date)
            AND (NOT coalesce(s.requires_lot,false) OR l.lot_code<>'') AND (NOT coalesce(s.requires_expiry,false) OR l.expires_on IS NOT NULL)
            THEN {RESERVABLE} ELSE 0 END AS Available,
          ((NOT coalesce(s.requires_lot,false) OR l.lot_code<>'') AND (NOT coalesce(s.requires_expiry,false) OR l.expires_on IS NOT NULL)) AS ControlComplete,
          coalesce(l.expires_on<=(now() AT TIME ZONE 'Europe/Madrid')::date,false) AS IsExpired,
          coalesce(l.expires_on>(now() AT TIME ZONE 'Europe/Madrid')::date AND l.expires_on<=(now() AT TIME ZONE 'Europe/Madrid')::date+coalesce((SELECT expiry_days FROM Management.inventory_alert_preferences WHERE tenant_id=l.tenant_id),30),false) AS IsExpiring,coalesce(p.is_active,false) AS ProductActive,p.unit_code AS UnitCode
        """.Replace("{RESERVABLE}",ReservableSql);
    private const string LotSource = """
         FROM Management.stock_lots l JOIN Management.products p ON p.id=l.product_id AND p.tenant_id=l.tenant_id
         LEFT JOIN Management.inventory_settings s ON s.tenant_id=l.tenant_id AND s.product_id=l.product_id
        """;
    private static readonly string ProductFields = """
        SELECT p.id AS Id,p.name AS Name,p.sku AS Sku,p.unit_code AS UnitCode,coalesce(p.is_active,false) AS IsActive,
          coalesce(s.requires_lot,false) AS RequiresLot,coalesce(s.requires_expiry,false) AS RequiresExpiry,
          coalesce(sum(l.on_hand),0) AS OnHand,coalesce(sum(l.reserved),0) AS Reserved,
          coalesce(sum({RESERVABLE}) FILTER(WHERE coalesce(p.is_active,false) AND NOT l.blocked AND (l.expires_on IS NULL OR l.expires_on>(now() AT TIME ZONE 'Europe/Madrid')::date) AND (NOT coalesce(s.requires_lot,false) OR l.lot_code<>'') AND (NOT coalesce(s.requires_expiry,false) OR l.expires_on IS NOT NULL)),0) AS Available,coalesce(s.minimum_available,0) AS MinimumAvailable
        FROM Management.products p LEFT JOIN Management.inventory_settings s ON s.tenant_id=p.tenant_id AND s.product_id=p.id
        LEFT JOIN Management.stock_lots l ON l.tenant_id=p.tenant_id AND l.product_id=p.id
        """.Replace("{RESERVABLE}",ReservableSql);
    private const string ProductGroup = " GROUP BY p.id,p.name,p.sku,p.unit_code,p.is_active,s.requires_lot,s.requires_expiry,s.minimum_available";
    private const string OrderLineFields = """
        SELECT id AS Id,product_id AS ProductId,product_name AS ProductName,sku AS Sku,category_name AS CategoryName,
          unit_code AS UnitCode,presentation_name AS PresentationName,factor AS Factor,quantity AS Quantity,delivered AS Delivered,
          price AS Price,discount AS Discount,tax_rate AS TaxRate,surcharge_rate AS SurchargeRate
        FROM Management.commercial_order_lines
        """;
    private const string DocFields = """
        SELECT id AS Id,order_id AS OrderId,original_id AS OriginalId,series AS Series,year AS Year,number AS Number,
          issued_at AS IssuedAt,issuer_name AS IssuerName,issuer_tax_id AS IssuerTaxId,issuer_address AS IssuerAddress,
          receiver_name AS ReceiverName,receiver_tax_id AS ReceiverTaxId,receiver_address AS ReceiverAddress,
          net AS Net,tax AS Tax,surcharge AS Surcharge,total AS Total,external_document_reference AS ExternalDocumentReference FROM Management.commercial_documents
        """;
    private const string DocLineFields = """
        SELECT id AS Id,order_line_id AS OrderLineId,product_name AS ProductName,sku AS Sku,category_name AS CategoryName,
          unit_code AS UnitCode,presentation_name AS PresentationName,quantity AS Quantity,base_quantity AS BaseQuantity,price AS Price,
          discount AS Discount,tax_rate AS TaxRate,surcharge_rate AS SurchargeRate,net AS Net,tax AS Tax,surcharge AS Surcharge,total AS Total
        FROM Management.commercial_document_lines
        """;
    private const string DocLotFields = """
        SELECT document_line_id AS DocumentLineId,lot_id AS LotId,lot_code AS LotCode,expires_on::timestamp AS ExpiresOn,base_quantity AS BaseQuantity
        FROM Management.commercial_document_lots
        """;
    private const string OrderFields = """
        SELECT o.id AS Id,coalesce(b.full_name,'Consumidor final no identificado') AS ClientName,o.status AS Status,o.created_at AS CreatedAt
        FROM Management.commercial_orders o LEFT JOIN Management.business_clients b ON b.id=o.client_id AND b.tenant_id=o.tenant_id
        """;
    private sealed record CollectionTotals(decimal Collected,int TotalPayments);
    private sealed record Receipt(Guid ActorId,string Action,string PayloadHash,Guid ResultId);
    private sealed record Item(Guid Id,string Name,string? Sku,string? CategoryName,string? UnitCode,decimal Price,decimal? TaxRate,bool IsActive,bool RequiresLot,bool RequiresExpiry);
    private sealed record Format(Guid Id,string Name,decimal Factor,decimal Price);
    private sealed record Lot(Guid Id,string LotCode,DateTime? ExpiresOn,decimal OnHand,decimal Reserved,bool Blocked);
    private sealed record Allocation(Guid LotId,decimal Reserved,string LotCode,DateTime? ExpiresOn,bool Blocked);
    private sealed record Names(string? IssuerName,string? IssuerTaxId,string? IssuerAddress,string? ReceiverName,string? ReceiverTaxId,string? ReceiverAddress,bool Anonymous=false,string? ExternalDocumentReference=null);
    private sealed record DocumentDraft(DocumentLine Line,DocumentLot[] Lots);
    private static OperationResult Bad(string message,int status=400)=>new(null,message,status);
    private static OperationResult Ok(Guid id)=>new(id,null);
    private static bool Quantity(decimal q)=>q>0 && q<=1_000_000_000m && decimal.Round(q,6)==q;
    private static bool Percent(decimal x)=>x>=0 && x<=100 && decimal.Round(x,2)==x;
    private static bool Amount(decimal x)=>x>0 && x<=999_999_999_999m && decimal.Round(x,2)==x;
    private static decimal Money(decimal x)=>Math.Round(x,2,MidpointRounding.AwayFromZero);
    private static bool Text(string? x,int max)=>!string.IsNullOrWhiteSpace(x)&&x.Trim().Length<=max&&!x.Contains('\0');
    private static bool Optional(string? x,int max)=>string.IsNullOrWhiteSpace(x)||Text(x,max);
    private static bool Usable(DateTime? expires,bool blocked,DateTime date)=>!blocked && (!expires.HasValue||expires.Value.Date>date);
    private static Task<DateTime> BusinessDate(IDbConnection c,IDbTransaction tx)=>c.ExecuteScalarAsync<DateTime>("SELECT "+Today+"::timestamp",transaction:tx);
    private static async Task<bool> Lock(IDbConnection c,IDbTransaction tx,Guid tenant,Guid actor,string[] permissions)
    {
        var a=new {TenantId=tenant,Actor=actor,Permissions=permissions,Count=permissions.Length};
        if(await c.ExecuteScalarAsync<Guid?>("SELECT c.id FROM Management.customers c JOIN Management.tenants t ON t.customer_id=c.id WHERE t.id=@TenantId FOR UPDATE OF c",a,tx) is null)return false;
        if(await c.ExecuteScalarAsync<Guid?>("SELECT id FROM Management.tenants WHERE id=@TenantId FOR UPDATE",a,tx) is null)return false;
        return await c.ExecuteScalarAsync<bool>("""
            SELECT EXISTS(SELECT 1 FROM Security.tenant_users m
             JOIN Security.users u ON u.id=m.user_id AND u.is_active
             JOIN Security.roles r ON r.id=m.role_id AND r.tenant_id=m.tenant_id AND r.is_active
             JOIN Management.tenants t ON t.id=m.tenant_id AND t.is_subscription_active
             JOIN Management.customers c ON c.id=t.customer_id AND c.is_active
             JOIN Management.subscription_plans p ON p.id=c.plan_id AND p.is_active AND p.max_products>=0
             WHERE m.tenant_id=@TenantId AND m.user_id=@Actor
              AND ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
              AND (SELECT count(DISTINCT pc.code) FROM Security.role_permissions rp JOIN Security.permissions pc ON pc.id=rp.permission_id
                WHERE rp.role_id IN (SELECT er.role_id FROM Security.effective_tenant_roles er WHERE er.tenant_id=m.tenant_id AND er.user_id=m.user_id)
                AND pc.is_active AND pc.code=ANY(@Permissions))=@Count)
            """,a,tx);
    }
    private async Task<OperationResult> Write(Guid tenant,Guid actor,Guid operation,string action,object payload,string[] permissions,Func<IDbConnection,IDbTransaction,Task<OperationResult>> work)
    {
        if(operation==Guid.Empty)return Bad("Identificador de operación obligatorio.");
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        if(!await Lock(c,tx,tenant,actor,permissions))return Bad("Permisos o suscripción no disponibles.",403);
        var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));
        var args=new {TenantId=tenant,OperationId=operation,Actor=actor,Action=action,Hash=hash};
        var receipt=await c.QuerySingleOrDefaultAsync<Receipt>("SELECT actor_id AS ActorId,action AS Action,payload_hash AS PayloadHash,result_id AS ResultId FROM Management.operation_receipts WHERE tenant_id=@TenantId AND operation_id=@OperationId",args,tx);
        if(receipt is not null)return receipt.ActorId==actor&&receipt.Action==action&&receipt.PayloadHash==hash?Ok(receipt.ResultId):Bad("La operación ya tiene otro contenido.",409);
        await c.ExecuteAsync("INSERT INTO Management.warehouses(tenant_id) VALUES(@TenantId) ON CONFLICT DO NOTHING",args,tx);
        var result=await work(c,tx);
        if(result.Id is Guid id&&result.Error is null)
        {
            await c.ExecuteAsync("INSERT INTO Management.operation_receipts(tenant_id,operation_id,actor_id,action,payload_hash,result_id) VALUES(@TenantId,@OperationId,@Actor,@Action,@Hash,@Id)",new {args.TenantId,args.OperationId,args.Actor,args.Action,args.Hash,Id=id},tx);
            await c.ExecuteAsync("INSERT INTO Security.audit_logs(tenant_id,user_id,action_id,entity_name,entity_id) VALUES(@TenantId,@Actor,'UPDATE',@Action,@Id)",new {args.TenantId,args.Actor,args.Action,Id=id},tx);
            tx.Commit();
        }
        return result;
    }
    private static readonly string[] InventoryPermissions=["inventory.read","inventory.manage"];
    private static readonly string[] OrderPermissions=["orders.read","orders.manage"];
    private static readonly string[] DeliveryPermissions=["orders.read","orders.manage","delivery_notes.read","delivery_notes.manage"];
    private static readonly string[] CollectionPermissions=["delivery_notes.read","collections.read","collections.manage"];
    private static Task<Item?> FindItem(IDbConnection c,IDbTransaction tx,Guid tenant,Guid product)=>c.QuerySingleOrDefaultAsync<Item>("""
        SELECT p.id AS Id,p.name AS Name,p.sku AS Sku,cat.name AS CategoryName,p.unit_code AS UnitCode,p.base_price AS Price,p.tax_percentage AS TaxRate,
          coalesce(p.is_active,false) AS IsActive,coalesce(s.requires_lot,false) AS RequiresLot,coalesce(s.requires_expiry,false) AS RequiresExpiry
        FROM Management.products p LEFT JOIN Management.categories cat ON cat.id=p.category_id AND cat.tenant_id=p.tenant_id
        LEFT JOIN Management.inventory_settings s ON s.tenant_id=p.tenant_id AND s.product_id=p.id
        WHERE p.tenant_id=@TenantId AND p.id=@ProductId
        """,new {TenantId=tenant,ProductId=product},tx);
    private static Task<Format?> FindFormat(IDbConnection c,IDbTransaction tx,Guid tenant,Guid product,Guid id)=>c.QuerySingleOrDefaultAsync<Format>("""
        SELECT id AS Id,name AS Name,base_quantity AS Factor,price AS Price FROM Management.product_presentations
        WHERE tenant_id=@TenantId AND product_id=@ProductId AND id=@Id AND is_active
        """,new {TenantId=tenant,ProductId=product,Id=id},tx);
    private static Task Move(IDbConnection c,IDbTransaction tx,Guid tenant,Guid actor,Guid lot,decimal qty,string kind,string reason,Guid? supplier=null,Guid? reference=null)=>
        c.ExecuteAsync("""
        INSERT INTO Management.stock_movements(tenant_id,lot_id,actor_id,kind,quantity,reason,supplier_id,reference_id)
        VALUES(@TenantId,@LotId,@Actor,@Kind,@Quantity,@Reason,@Supplier,@Reference)
        """,new {TenantId=tenant,LotId=lot,Actor=actor,Kind=kind,Quantity=qty,Reason=reason,Supplier=supplier,Reference=reference},tx);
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
        if(input.MinimumAvailable is decimal minimum&&(minimum<0||minimum>StockQuantity.Maximum||(minimum!=0&&!StockQuantity.Exact(minimum,item.UnitCode))))return Bad("El stock mínimo debe respetar la unidad base del producto.");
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
        if(input is null||!Quantity(input.Quantity)||!Optional(input.LotCode,100))return (null,"Cantidad o lote no válidos.");
        var item=await FindItem(c,tx,tenant,input.ProductId);
        if(item is null||!item.IsActive||string.IsNullOrEmpty(item.UnitCode))return (null,"Producto activo con unidad necesaria.");
        var code=input.LotCode?.Trim()??"";
        if(item.RequiresLot&&code.Length==0)return (null,"Introduce el código de lote obligatorio del producto.");
        if(item.RequiresExpiry&&!input.ExpiresOn.HasValue)return (null,"Introduce la fecha de caducidad obligatoria del producto.");
        if(input.ExpiresOn.HasValue&&input.ExpiresOn.Value<=date)return (null,"No se admite recepción de mercancía caducada.");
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
            if(input.ReceiptId==Guid.Empty||input.Version<0||input.Lines is null||input.Lines.Length>100||!Optional(input.Reference,180))
                return Bad("Recepción no válida; máximo 100 líneas y 180 caracteres de referencia.");
            var key=new {TenantId=tenant,Actor=actor,Id=input.ReceiptId,input.Version};
            var current=await c.QuerySingleOrDefaultAsync<StoredReceipt>("SELECT supplier_id AS SupplierId,version AS Version,status AS Status,lines::text AS Lines,allow_repeated_reference AS AllowRepeatedReference FROM Management.inventory_receipts WHERE tenant_id=@TenantId AND actor_id=@Actor AND id=@Id",key,tx);
            if(current is null&&input.Version!=0||current is not null&&(current.Version!=input.Version||current.Status!="DRAFT"))
                return Bad("La recepción ya se confirmó o cambió en otra sesión. Vuelve a abrirla.",409);
            // Reject reuse of an identifier belonging to another user before any movements.
            if(current is null&&await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.inventory_receipts WHERE tenant_id=@TenantId AND id=@Id)",key,tx))
                return Bad("Recepción no disponible.",409);
            if(confirm&&(input.SupplierId is null||input.Lines.Length==0))return Bad("Selecciona un proveedor y añade al menos un producto.");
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
        if(input.Quantity < -StockQuantity.Maximum||input.Quantity>StockQuantity.Maximum||input.Quantity==0||!Text(input.Reason,250))return Bad("Introduce una cantidad distinta de cero y un motivo.");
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
            if(input.DraftId==Guid.Empty||input.Version<0||input.Lines is null||input.Lines.Length>100)return Bad("Borrador no válido.");
            var existing=await FindDraft(c,tx,tenant,actor,input.DraftId);
            if(existing is null&&input.Version!=0||existing is not null&&existing.Version!=input.Version)return Bad("El borrador ha cambiado. Vuelve a abrirlo antes de editar.",409);
            if(input.ClientId.HasValue&&!await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.business_clients WHERE tenant_id=@TenantId AND id=@ClientId AND is_active)",new {TenantId=tenant,input.ClientId},tx))return Bad("Cliente no disponible.");
            var lines=new List<OrderDraftLine>();
            foreach(var line in input.Lines)
            {
                if(line is null||!Quantity(line.Quantity)||!Percent(line.Discount)||!Percent(line.SurchargeRate))return Bad("Cantidad, descuento o recargo no válidos.");
                var item=await FindItem(c,tx,tenant,line.ProductId);
                if(item is null||!item.IsActive||string.IsNullOrWhiteSpace(item.UnitCode))return Bad("Producto no disponible.");
                decimal factor=1,price=item.Price;var name=item.Name;
                if(line.PresentationId is Guid fid)
                {
                    var format=await FindFormat(c,tx,tenant,item.Id,fid);if(format is null)return Bad("Presentación no disponible.");
                    factor=format.Factor;price=format.Price;name+=" · "+format.Name;
                }
                if(!StockQuantity.Convert(line.Quantity,item.UnitCode,factor,line.PresentationId.HasValue).HasValue)return Bad(StockQuantity.Hint(item.UnitCode,line.PresentationId.HasValue));
                if(price<0||line.Quantity*price>999_999_999_999m)return Bad("Importe fuera de límites.");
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
            if(input.Method is not ("CASH" or "CARD" or "TRANSFER" or "OTHER")||!Optional(input.Reference,150))return Bad("Medio de cobro o referencia no válidos.");
            var draft=await FindDraft(c,tx,tenant,actor,id);
            if(draft is null||draft.Version!=input.Version)return Bad("Borrador no disponible o modificado.",409);
            if(input.Anonymous?(draft.ClientId.HasValue||!Text(input.Reference,150)):!draft.ClientId.HasValue)return Bad("Selecciona un cliente o confirma venta anónima con referencia del documento fiscal externo.");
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
        await c.ExecuteAsync("INSERT INTO Management.commercial_orders(id,tenant_id,client_id,status,external_document_reference) VALUES(@Id,@TenantId,@ClientId,'RESERVED',@Reference)",new {Id=id,TenantId=tenant,ClientId=anonymousReference is null?(Guid?)input.ClientId:null,Reference=anonymousReference},tx);
        foreach(var line in input.Lines)
        {
            if(line is null||!Quantity(line.Quantity)||!Percent(line.Discount)||!Percent(line.SurchargeRate)||(anonymousReference is not null&&line.SurchargeRate!=0))return Bad("Cantidad, descuento o recargo no válidos. La venta anónima no admite recargo de equivalencia.");
            var item=await FindItem(c,tx,tenant,line.ProductId);
            if(item is null||!item.IsActive||string.IsNullOrWhiteSpace(item.UnitCode)||item.TaxRate is not decimal tax||!Percent(tax))return Bad("Producto sin unidad o impuesto válido.");
            decimal factor=1,price=item.Price;string? presentation=null;var unit=item.UnitCode;
            if(line.PresentationId is Guid fid)
            {
                var format=await FindFormat(c,tx,tenant,item.Id,fid);if(format is null)return Bad("Presentación no disponible.");
                factor=format.Factor;price=format.Price;presentation=format.Name;
            }
            var converted=StockQuantity.Convert(line.Quantity,unit,factor,line.PresentationId.HasValue);
            if(converted is not decimal qty)return Bad(StockQuantity.Hint(unit,line.PresentationId.HasValue)+" La equivalencia también debe ser válida para la unidad base.");
            if(price<0||line.Quantity*price>999_999_999_999m)return Bad("Importe fuera de límites.");
            var lineId=Guid.NewGuid();
            await c.ExecuteAsync("""
                INSERT INTO Management.commercial_order_lines(id,tenant_id,order_id,product_id,product_name,sku,category_name,unit_code,presentation_name,factor,quantity,price,discount,tax_rate,surcharge_rate)
                VALUES(@LineId,@TenantId,@OrderId,@ProductId,@Name,@Sku,@CategoryName,@Unit,@Presentation,@Factor,@Quantity,@Price,@Discount,@Tax,@SurchargeRate)
                """,new {LineId=lineId,TenantId=tenant,OrderId=id,ProductId=item.Id,item.Name,item.Sku,item.CategoryName,Unit=unit,Presentation=presentation,Factor=factor,line.Quantity,Price=price,line.Discount,Tax=tax,line.SurchargeRate},tx);
            var lots=(await c.QueryAsync<Lot>("SELECT id AS Id,lot_code AS LotCode,expires_on::timestamp AS ExpiresOn,on_hand AS OnHand,reserved AS Reserved,blocked AS Blocked FROM Management.stock_lots WHERE tenant_id=@TenantId AND product_id=@ProductId AND on_hand>reserved AND "+Eligible+" AND (NOT @RequiresLot OR lot_code<>'') AND (NOT @RequiresExpiry OR expires_on IS NOT NULL) ORDER BY expires_on NULLS LAST,created_at,id",new {TenantId=tenant,ProductId=item.Id,item.RequiresLot,item.RequiresExpiry},tx)).ToArray();
            foreach(var lot in lots)
            {
                var take=Math.Min(qty,StockQuantity.Reservable(lot.OnHand-lot.Reserved,unit));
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
        if(await OrderState(c,tx,tenant,id)!="RESERVED")return Bad("El pedido no está reservado.",409);
        if(await c.ExecuteScalarAsync<bool>("""
          SELECT EXISTS(SELECT 1 FROM Management.order_lot_allocations a JOIN Management.stock_lots l ON l.id=a.lot_id AND l.tenant_id=a.tenant_id
          JOIN Management.commercial_order_lines ol ON ol.id=a.line_id AND ol.tenant_id=a.tenant_id
          WHERE a.tenant_id=@TenantId AND ol.order_id=@Id AND a.reserved>0 AND (l.blocked OR l.expires_on<=(now() AT TIME ZONE 'Europe/Madrid')::date))
          """,new {TenantId=tenant,Id=id},tx))return Bad("Hay lotes reservados bloqueados o caducados. Cancela y rehace el pedido.",409);
        await SetOrderState(c,tx,tenant,id,"PREPARED");return Ok(id);
    });
    public Task<OperationResult> Cancel(Guid tenant,Guid actor,Guid id,OrderActionInput input)=>Write(tenant,actor,input.OperationId,"OrderCancel",new {id,input},OrderPermissions,async(c,tx)=>{
        if(await OrderState(c,tx,tenant,id) is not ("RESERVED" or "PREPARED" or "PARTIAL"))return Bad("No hay reservas pendientes.",409);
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
    private static decimal Net(OrderLine line,decimal quantity)=>Money(line.Price*quantity*(1-line.Discount/100));
    private static decimal Tax(decimal net,decimal rate)=>Money(net*rate/100);
    private static Task<Names?> PartyNames(IDbConnection c,IDbTransaction? tx,Guid tenant,Guid order)=>c.QuerySingleOrDefaultAsync<Names>("""
        SELECT coalesce(nullif(btrim(t.legal_name),''),t.commercial_name) AS IssuerName,t.tax_id AS IssuerTaxId,
         CASE WHEN nullif(btrim(t.address),'') IS NOT NULL THEN concat_ws(' ',btrim(t.address),nullif(btrim(t.postal_code),'')) END AS IssuerAddress,
         coalesce(b.full_name,'Consumidor final no identificado') AS ReceiverName,coalesce(b.tax_id,'') AS ReceiverTaxId,coalesce(b.address,'') AS ReceiverAddress,
         o.client_id IS NULL AS Anonymous,o.external_document_reference AS ExternalDocumentReference
        FROM Management.commercial_orders o JOIN Management.tenants t ON t.id=o.tenant_id
        LEFT JOIN Management.business_clients b ON b.id=o.client_id AND b.tenant_id=o.tenant_id
        WHERE o.tenant_id=@TenantId AND o.id=@OrderId
        """,new {TenantId=tenant,OrderId=order},tx);
    private static OrderDeliveryReadiness DeliveryReadiness(Names? names)
    {
        static string[] Missing(string? name,string? taxId,string? address)=>new[]{(!Text(name,150)?"Nombre o razón social":null),(!Text(taxId,20)?"Identificación fiscal":null),(!Text(address,400)?"Dirección":null)}.OfType<string>().ToArray();
        return new(Missing(names?.IssuerName,names?.IssuerTaxId,names?.IssuerAddress),names?.Anonymous==true&&Text(names.ExternalDocumentReference,150)?[]:Missing(names?.ReceiverName,names?.ReceiverTaxId,names?.ReceiverAddress));
    }
    private static async Task<Guid> InsertDocument(IDbConnection c,IDbTransaction tx,Guid tenant,Guid order,Guid? original,Names names,DocumentDraft[] drafts)
    {
        var series=original.HasValue?"DEV":names.Anonymous?"VTA":"ALB";
        var year=(await BusinessDate(c,tx)).Year;
        var number=await c.ExecuteScalarAsync<int>("""
            INSERT INTO Management.commercial_document_series(tenant_id,series,year,last_number) VALUES(@TenantId,@Series,@Year,1)
            ON CONFLICT(tenant_id,series,year) DO UPDATE SET last_number=Management.commercial_document_series.last_number+1
            RETURNING last_number
            """,new {TenantId=tenant,Series=series,Year=year},tx);
        var id=Guid.NewGuid();
        var net=drafts.Sum(d=>d.Line.Net);var tax=drafts.Sum(d=>d.Line.Tax);var surcharge=drafts.Sum(d=>d.Line.Surcharge);
        await c.ExecuteAsync("""
            INSERT INTO Management.commercial_documents(id,tenant_id,order_id,original_id,series,year,number,issuer_name,issuer_tax_id,issuer_address,receiver_name,receiver_tax_id,receiver_address,net,tax,surcharge,total,logo_bytes,logo_width,logo_height,external_document_reference)
            VALUES(@Id,@TenantId,@OrderId,@Original,@Series,@Year,@Number,@IssuerName,@IssuerTaxId,@IssuerAddress,@ReceiverName,@ReceiverTaxId,@ReceiverAddress,@Net,@Tax,@Surcharge,@Total,
              (SELECT logo_bytes FROM Management.commercial_branding WHERE tenant_id=@TenantId),
              (SELECT logo_width FROM Management.commercial_branding WHERE tenant_id=@TenantId),
              (SELECT logo_height FROM Management.commercial_branding WHERE tenant_id=@TenantId),@ExternalDocumentReference)
            """,new {Id=id,TenantId=tenant,OrderId=order,Original=original,Series=series,Year=year,Number=number,names.IssuerName,names.IssuerTaxId,names.IssuerAddress,names.ReceiverName,names.ReceiverTaxId,names.ReceiverAddress,names.ExternalDocumentReference,Net=net,Tax=tax,Surcharge=surcharge,Total=net+tax+surcharge},tx);
        foreach(var draft in drafts)
        {
            var l=draft.Line;
            await c.ExecuteAsync("""
                INSERT INTO Management.commercial_document_lines(id,tenant_id,document_id,order_line_id,product_name,sku,category_name,unit_code,presentation_name,quantity,base_quantity,price,discount,tax_rate,surcharge_rate,net,tax,surcharge,total)
                VALUES(@Id,@TenantId,@DocumentId,@OrderLineId,@ProductName,@Sku,@CategoryName,@UnitCode,@PresentationName,@Quantity,@BaseQuantity,@Price,@Discount,@TaxRate,@SurchargeRate,@Net,@Tax,@Surcharge,@Total)
                """,new {l.Id,TenantId=tenant,DocumentId=id,l.OrderLineId,l.ProductName,l.Sku,l.CategoryName,l.UnitCode,l.PresentationName,l.Quantity,l.BaseQuantity,l.Price,l.Discount,l.TaxRate,l.SurchargeRate,l.Net,l.Tax,l.Surcharge,l.Total},tx);
            foreach(var lot in draft.Lots)
                await c.ExecuteAsync("""
                    INSERT INTO Management.commercial_document_lots(tenant_id,document_line_id,lot_id,lot_code,expires_on,base_quantity)
                    VALUES(@TenantId,@DocumentLineId,@LotId,@LotCode,CAST(@ExpiresOn AS date),@BaseQuantity)
                    """,new {TenantId=tenant,lot.DocumentLineId,lot.LotId,lot.LotCode,lot.ExpiresOn,lot.BaseQuantity},tx);
        }
        return id;
    }
    public Task<OperationResult> Deliver(Guid tenant,Guid actor,Guid id,DeliverInput input)=>Write(tenant,actor,input.OperationId,"OrderDeliver",new {id,input},DeliveryPermissions,(c,tx)=>DeliverCore(c,tx,tenant,actor,id,input));
    private static async Task<OperationResult> DeliverCore(IDbConnection c,IDbTransaction tx,Guid tenant,Guid actor,Guid id,DeliverInput input)
    {
        if(await OrderState(c,tx,tenant,id) is not ("PREPARED" or "PARTIAL"))return Bad("Prepara primero el pedido.",409);
        if(input.Lines is null||input.Lines.Length is <1 or >100||input.Lines.Any(x=>x is null||!Quantity(x.Quantity))||input.Lines.Select(x=>x.LineId).Distinct().Count()!=input.Lines.Length)return Bad("Indica cantidades de entrega válidas y sin duplicados.");
        var names=await PartyNames(c,tx,tenant,id);
        var readiness=DeliveryReadiness(names);
        if(names is null||!readiness.Ready)
            return Bad("No se puede emitir el albarán. "+(readiness.CompanyMissing.Length>0?"Empresa: "+string.Join(", ",readiness.CompanyMissing)+". ":"")+(readiness.ClientMissing.Length>0?"Cliente: "+string.Join(", ",readiness.ClientMissing)+".":""),409);
        var lines=(await c.QueryAsync<OrderLine>(OrderLineFields+" WHERE tenant_id=@TenantId AND order_id=@Id",new {TenantId=tenant,Id=id},tx)).ToDictionary(x=>x.Id);
        var date=await BusinessDate(c,tx);
        var drafts=new List<DocumentDraft>();
        foreach(var requested in input.Lines)
        {
            if(!lines.TryGetValue(requested.LineId,out var line)||requested.Quantity>line.Quantity-line.Delivered)return Bad("Cantidad superior a la pendiente.",409);
            var converted=StockQuantity.Convert(requested.Quantity,line.UnitCode,line.Factor,line.PresentationName is not null);
            if(converted is not decimal remaining)return Bad(StockQuantity.Hint(line.UnitCode,line.PresentationName is not null)+" La equivalencia también debe ser válida para la unidad base.");
            var docLine=Guid.NewGuid();
            var docLots=new List<DocumentLot>();
            var allocations=(await c.QueryAsync<Allocation>("""
                SELECT a.lot_id AS LotId,a.reserved AS Reserved,l.lot_code AS LotCode,l.expires_on::timestamp AS ExpiresOn,l.blocked AS Blocked
                FROM Management.order_lot_allocations a JOIN Management.stock_lots l ON l.id=a.lot_id AND l.tenant_id=a.tenant_id
                WHERE a.tenant_id=@TenantId AND a.line_id=@LineId AND a.reserved>0 ORDER BY l.expires_on NULLS LAST,l.created_at,l.id
                """,new {TenantId=tenant,LineId=line.Id},tx)).ToArray();
            foreach(var allocation in allocations)
            {
                if(!Usable(allocation.ExpiresOn,allocation.Blocked,date))return Bad("El lote reservado ya no es apto. Cancela lo pendiente y reserva de nuevo.",409);
                var take=Math.Min(remaining,allocation.Reserved);
                if(!StockQuantity.Exact(take,line.UnitCode))return Bad("La reserva histórica contiene fracciones incompatibles con la unidad. Cancela lo pendiente y reserva de nuevo.",409);
                await c.ExecuteAsync("""
                    UPDATE Management.stock_lots SET on_hand=on_hand-@Take,reserved=reserved-@Take WHERE tenant_id=@TenantId AND id=@LotId;
                    UPDATE Management.order_lot_allocations SET reserved=reserved-@Take WHERE tenant_id=@TenantId AND line_id=@LineId AND lot_id=@LotId
                    """,new {TenantId=tenant,LineId=line.Id,allocation.LotId,Take=take},tx);
                await Move(c,tx,tenant,actor,allocation.LotId,-take,"DELIVERY","Entrega de pedido",reference:id);
                docLots.Add(new(docLine,allocation.LotId,allocation.LotCode,allocation.ExpiresOn,take));
                remaining-=take;if(remaining==0)break;
            }
            if(remaining!=0)return Bad("Reserva insuficiente.",409);
            var next=line.Delivered+requested.Quantity;
            var oldNet=Net(line,line.Delivered);var newNet=Net(line,next);
            var net=newNet-oldNet;var tax=Tax(newNet,line.TaxRate)-Tax(oldNet,line.TaxRate);
            var surcharge=Tax(newNet,line.SurchargeRate)-Tax(oldNet,line.SurchargeRate);
            var output=new DocumentLine(docLine,line.Id,line.ProductName,line.Sku,line.CategoryName,line.UnitCode,line.PresentationName,requested.Quantity,requested.Quantity*line.Factor,line.Price,line.Discount,line.TaxRate,line.SurchargeRate,net,tax,surcharge,net+tax+surcharge);
            drafts.Add(new(output,docLots.ToArray()));
            await c.ExecuteAsync("UPDATE Management.commercial_order_lines SET delivered=@Next WHERE tenant_id=@TenantId AND id=@LineId",new {TenantId=tenant,LineId=line.Id,Next=next},tx);
        }
        var doc=await InsertDocument(c,tx,tenant,id,null,names,drafts.ToArray());
        var pending=await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.commercial_order_lines WHERE tenant_id=@TenantId AND order_id=@Id AND delivered<quantity)",new {TenantId=tenant,Id=id},tx);
        await SetOrderState(c,tx,tenant,id,pending?"PARTIAL":"DELIVERED");return Ok(doc);
    }
    private static async Task<DocumentDetails?> GetDocument(IDbConnection c,IDbTransaction? tx,Guid tenant,Guid id)
    {
        var a=new {TenantId=tenant,Id=id};
        var row=await c.QuerySingleOrDefaultAsync<DocumentRow>(DocFields+" WHERE tenant_id=@TenantId AND id=@Id",a,tx);
        if(row is null)return null;
        var lines=(await c.QueryAsync<DocumentLine>(DocLineFields+" WHERE tenant_id=@TenantId AND document_id=@Id ORDER BY id",a,tx)).ToArray();
        var lots=(await c.QueryAsync<DocumentLot>(DocLotFields+" WHERE tenant_id=@TenantId AND document_line_id=ANY(@Ids) ORDER BY lot_code,lot_id",new {TenantId=tenant,Ids=lines.Select(x=>x.Id).ToArray()},tx)).ToArray();
        return new(row,lines,lots);
    }
    public async Task<DocumentDetails?> Document(Guid tenant,Guid id)
    { using var c=await factory.CreateConnectionAsync();return await GetDocument(c,null,tenant,id); }
    public async Task<DocumentPage> Documents(Guid tenant,int offset,int pageSize=50,bool includeCollections=false)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var a=new {TenantId=tenant,Offset=offset,PageSize=pageSize};
        var rows=(await c.QueryAsync<DocumentRow>(DocFields+" WHERE tenant_id=@TenantId ORDER BY issued_at DESC,id LIMIT @PageSize OFFSET @Offset",a,tx)).ToArray();
        var total=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.commercial_documents WHERE tenant_id=@TenantId",a,tx);
        DocumentCollectionSummary[]? summaries=null;
        if(includeCollections)
            summaries=(await c.QueryAsync<DocumentCollectionSummary>("""
                SELECT d.id AS DocumentId, p.collected AS Collected,
                    CASE WHEN d.original_id IS NOT NULL OR r.returned THEN 0 ELSE d.total-p.collected END AS Pending,
                    (d.original_id IS NOT NULL OR r.returned) AS Returned
                FROM Management.commercial_documents d
                CROSS JOIN LATERAL (SELECT coalesce(sum(amount),0) AS collected FROM Management.commercial_collections
                    WHERE tenant_id=d.tenant_id AND document_id=d.id) p
                CROSS JOIN LATERAL (SELECT EXISTS(SELECT 1 FROM Management.commercial_documents
                    WHERE tenant_id=d.tenant_id AND original_id=d.id) AS returned) r
                WHERE d.tenant_id=@TenantId AND d.id=ANY(@Ids)
                """,new {TenantId=tenant,Ids=rows.Select(x=>x.Id).ToArray()},tx)).ToArray();
        tx.Commit();return new(rows,total,summaries);
    }
    private static async Task<CollectionStatus?> GetCollections(IDbConnection c,IDbTransaction? tx,Guid tenant,Guid id,int offset=0,int pageSize=50)
    {
        var a=new {TenantId=tenant,Id=id,Offset=offset,PageSize=pageSize};
        var doc=await c.QuerySingleOrDefaultAsync<DocumentRow>(DocFields+" WHERE tenant_id=@TenantId AND id=@Id",a,tx);
        if(doc is null)return null;
        var payments=(await c.QueryAsync<CollectionRow>("""
            SELECT id AS Id,amount AS Amount,method AS Method,reference AS Reference,collected_at AS CollectedAt
            FROM Management.commercial_collections WHERE tenant_id=@TenantId AND document_id=@Id ORDER BY collected_at DESC,id LIMIT @PageSize OFFSET @Offset
            """,a,tx)).ToArray();
        var returned=doc.OriginalId.HasValue||await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.commercial_documents WHERE tenant_id=@TenantId AND original_id=@Id)",a,tx);
        var totals=await c.QuerySingleAsync<CollectionTotals>("SELECT coalesce(sum(amount),0) AS Collected,count(*)::int AS TotalPayments FROM Management.commercial_collections WHERE tenant_id=@TenantId AND document_id=@Id",a,tx);
        return new(id,doc.Total,totals.Collected,returned?0:doc.Total-totals.Collected,returned,payments,totals.TotalPayments);
    }
    public async Task<CollectionStatus?> Collections(Guid tenant,Guid id,int offset=0,int pageSize=50)
    { using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);var result=await GetCollections(c,tx,tenant,id,offset,pageSize);tx.Commit();return result; }
    public Task<OperationResult> Collect(Guid tenant,Guid actor,Guid id,CollectionInput input)=>Write(tenant,actor,input.OperationId,"DocumentCollection",new {id,input},CollectionPermissions,async(c,tx)=>{
        if(!Amount(input.Amount)||input.Method is not ("CASH" or "CARD" or "TRANSFER" or "OTHER")||!Optional(input.Reference,150))return Bad("Importe o medio de cobro no válido.");
        var status=await GetCollections(c,tx,tenant,id);
        if(status is null)return Bad("Documento no disponible.",404);
        if(status.Returned||input.Amount>status.Pending)return Bad("No se puede cobrar más que el saldo pendiente.",409);
        var payment=Guid.NewGuid();
        await c.ExecuteAsync("""
            INSERT INTO Management.commercial_collections(id,tenant_id,document_id,amount,method,reference,actor_id)
            VALUES(@Id,@TenantId,@DocumentId,@Amount,@Method,@Reference,@Actor)
            """,new {Id=payment,TenantId=tenant,DocumentId=id,input.Amount,input.Method,Reference=input.Reference?.Trim(),Actor=actor},tx);
        return Ok(payment);
    });
    public Task<OperationResult> Return(Guid tenant,Guid actor,Guid id,OrderActionInput input)=>Write(tenant,actor,input.OperationId,"DocumentReturn",new {id,input},DeliveryPermissions,async(c,tx)=>{
        var original=await GetDocument(c,tx,tenant,id);if(original is null)return Bad("Documento no disponible.",404);
        var status=await GetCollections(c,tx,tenant,id);
        if(status is null||status.Returned||status.Collected!=0)return Bad("Solo se admite devolución completa de un albarán sin cobros ni devolución anterior.",409);
        var drafts=new List<DocumentDraft>();
        foreach(var line in original.Lines)
        {
            var lid=Guid.NewGuid();
            var lots=original.Lots.Where(x=>x.DocumentLineId==line.Id).Select(x=>x with {DocumentLineId=lid,BaseQuantity=-x.BaseQuantity}).ToArray();
            foreach(var lot in lots)
            {
                await c.ExecuteAsync("UPDATE Management.stock_lots SET on_hand=on_hand+@Quantity WHERE tenant_id=@TenantId AND id=@LotId",new {TenantId=tenant,lot.LotId,Quantity=-lot.BaseQuantity},tx);
                await Move(c,tx,tenant,actor,lot.LotId,-lot.BaseQuantity,"RETURN","Devolución de albarán",reference:id);
            }
            drafts.Add(new(line with {Id=lid,Quantity=-line.Quantity,BaseQuantity=-line.BaseQuantity,Net=-line.Net,Tax=-line.Tax,Surcharge=-line.Surcharge,Total=-line.Total},lots));
        }
        var d=original.Document;
        var names=new Names(d.IssuerName,d.IssuerTaxId,d.IssuerAddress,d.ReceiverName,d.ReceiverTaxId,d.ReceiverAddress,d.Series=="VTA",d.ExternalDocumentReference);
        return Ok(await InsertDocument(c,tx,tenant,d.OrderId,id,names,drafts.ToArray()));
    });
    public async Task<ReportSummary> Summary(Guid tenant)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.QuerySingleAsync<ReportSummary>("""
            SELECT (SELECT count(*)::int FROM Management.commercial_orders WHERE tenant_id=@TenantId AND status IN ('RESERVED','PREPARED','PARTIAL')) AS PendingOrders,
             (SELECT count(*)::int FROM Management.stock_lots WHERE tenant_id=@TenantId AND on_hand>0 AND expires_on>(now() AT TIME ZONE 'Europe/Madrid')::date AND expires_on<=(now() AT TIME ZONE 'Europe/Madrid')::date+coalesce((SELECT expiry_days FROM Management.inventory_alert_preferences WHERE tenant_id=@TenantId),30)) AS ExpiringLots,
             coalesce((SELECT sum(total) FROM Management.commercial_documents WHERE tenant_id=@TenantId),0) AS DeliveredTotal,
             coalesce((SELECT sum(amount) FROM Management.commercial_collections WHERE tenant_id=@TenantId),0) AS Collected,
             coalesce((SELECT sum(total) FROM Management.commercial_documents WHERE tenant_id=@TenantId),0)-coalesce((SELECT sum(amount) FROM Management.commercial_collections WHERE tenant_id=@TenantId),0) AS Pending
            """,new {TenantId=tenant});
    }
    public async Task RefreshInventoryAlerts(CancellationToken cancellationToken)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        if(!await c.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT pg_try_advisory_xact_lock(284714025)",transaction:tx,cancellationToken:cancellationToken)))return;
        var run=Guid.NewGuid();
        var sql="""
            WITH active_tenants AS (
              SELECT t.id FROM Management.tenants t JOIN Management.customers c ON c.id=t.customer_id
              JOIN Management.subscription_plans p ON p.id=c.plan_id AND p.is_active
              WHERE t.is_subscription_active AND c.is_active AND
              ((c.status_id='trialing' AND c.trial_end_date>now()) OR (c.status_id IN ('active','past_due') AND (c.subscription_end_date IS NULL OR c.subscription_end_date>now())))
            ), balances AS (
              SELECT p.tenant_id,p.id,p.name,coalesce(s.minimum_available,0) AS minimum_available,
              coalesce(sum({RESERVABLE}) FILTER (WHERE NOT l.blocked AND (l.expires_on IS NULL OR l.expires_on>(now() AT TIME ZONE 'Europe/Madrid')::date)
              AND (NOT coalesce(s.requires_lot,false) OR l.lot_code<>'') AND (NOT coalesce(s.requires_expiry,false) OR l.expires_on IS NOT NULL)),0) AS available
              FROM Management.products p JOIN active_tenants t ON t.id=p.tenant_id
              LEFT JOIN Management.inventory_settings s ON s.tenant_id=p.tenant_id AND s.product_id=p.id
              LEFT JOIN Management.stock_lots l ON l.tenant_id=p.tenant_id AND l.product_id=p.id
              WHERE p.is_active GROUP BY p.tenant_id,p.id,p.name,s.minimum_available
            ), alerts AS (
              SELECT tenant_id,id AS subject_id,CASE WHEN available<=0 THEN 'ZERO_STOCK' ELSE 'LOW_STOCK' END AS kind,name AS product_name,NULL::date AS expiry FROM balances WHERE available<=minimum_available
              UNION ALL
              SELECT l.tenant_id,l.id,CASE WHEN l.expires_on<=(now() AT TIME ZONE 'Europe/Madrid')::date THEN 'EXPIRED' ELSE 'EXPIRING' END,p.name,l.expires_on
              FROM Management.stock_lots l JOIN active_tenants t ON t.id=l.tenant_id
              JOIN Management.products p ON p.id=l.product_id AND p.tenant_id=l.tenant_id
              LEFT JOIN Management.inventory_alert_preferences ap ON ap.tenant_id=l.tenant_id
              WHERE p.is_active AND l.on_hand>0 AND l.expires_on<=(now() AT TIME ZONE 'Europe/Madrid')::date+coalesce(ap.expiry_days,30)
            )
            INSERT INTO Management.inventory_alerts(tenant_id,subject_id,kind,product_name,expiry,scan_id)
            SELECT tenant_id,subject_id,kind,product_name,expiry,@Run FROM alerts
            ON CONFLICT(tenant_id,subject_id,kind) DO UPDATE SET scan_id=EXCLUDED.scan_id,product_name=EXCLUDED.product_name,expiry=EXCLUDED.expiry,last_seen=now();
            DELETE FROM Management.inventory_alerts WHERE scan_id<>@Run;
            INSERT INTO Management.inventory_alert_mail(tenant_id,user_id,mail_day)
            SELECT r.tenant_id,r.user_id,(now() AT TIME ZONE 'Europe/Madrid')::date FROM Management.inventory_alert_recipients r
            WHERE EXISTS(SELECT 1 FROM Management.inventory_alerts a WHERE a.tenant_id=r.tenant_id)
            ON CONFLICT(tenant_id,user_id,mail_day) DO NOTHING;
            """.Replace("{RESERVABLE}",ReservableSql);
        await c.ExecuteAsync(new CommandDefinition(sql,new {Run=run},tx,commandTimeout:60,cancellationToken:cancellationToken));
        tx.Commit();
    }
    public async Task<AlertPreferences> AlertPreferences(Guid tenant)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.QuerySingleOrDefaultAsync<AlertPreferences>("SELECT expiry_days AS ExpiryDays,email_enabled AS EmailEnabled FROM Management.inventory_alert_preferences WHERE tenant_id=@TenantId",new {TenantId=tenant})??new(30,false);
    }
    public Task<OperationResult> SetAlertPreferences(Guid tenant,Guid actor,SaveAlertPreferences input)
        =>Write(tenant,actor,input.OperationId,"AlertPreferences",input,["inventory.read","tenant.manage"],async(c,tx)=>{
            if(input.ExpiryDays is <1 or >365)return Bad("Indica entre 1 y 365 días.");
            await c.ExecuteAsync("""
                INSERT INTO Management.inventory_alert_preferences(tenant_id,expiry_days,email_enabled) VALUES(@TenantId,@ExpiryDays,@EmailEnabled)
                ON CONFLICT(tenant_id) DO UPDATE SET expiry_days=EXCLUDED.expiry_days,email_enabled=EXCLUDED.email_enabled
                """,new {TenantId=tenant,input.ExpiryDays,input.EmailEnabled},tx);
            return Ok(tenant);
        });
    public async Task<AlertMailClaim?> ClaimAlertMail(CancellationToken cancellationToken)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction();
        await c.ExecuteAsync(new CommandDefinition("""
            UPDATE Management.inventory_alert_mail SET status='CANCELLED',completed_at=now(),claim_id=NULL,lease_until=NULL
            WHERE status='PENDING' AND mail_day<(now() AT TIME ZONE 'Europe/Madrid')::date AND (lease_until IS NULL OR lease_until<now());
            UPDATE Management.inventory_alert_mail SET status='FAILED',completed_at=now(),claim_id=NULL,lease_until=NULL
            WHERE status='PENDING' AND attempts>=5 AND (lease_until IS NULL OR lease_until<now());
            """,transaction:tx,cancellationToken:cancellationToken));
        var claim=await c.QuerySingleOrDefaultAsync<AlertMailClaim>(new CommandDefinition("""
            WITH candidate AS (
              SELECT id FROM Management.inventory_alert_mail WHERE status='PENDING' AND attempts<5
              AND mail_day=(now() AT TIME ZONE 'Europe/Madrid')::date
              AND next_attempt<=now() AND (lease_until IS NULL OR lease_until<now())
              ORDER BY next_attempt,id LIMIT 1 FOR UPDATE SKIP LOCKED
            )
            UPDATE Management.inventory_alert_mail m SET claim_id=@Claim,lease_until=now()+interval '5 minutes',attempts=attempts+1
            FROM candidate WHERE m.id=candidate.id RETURNING m.id AS Id,m.claim_id AS ClaimId
            """,new {Claim=Guid.NewGuid()},tx,cancellationToken:cancellationToken));
        tx.Commit();return claim;
    }
    public async Task<AlertMailRecipient?> AlertMailRecipient(Guid id,Guid claimId,CancellationToken cancellationToken)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.QuerySingleOrDefaultAsync<AlertMailRecipient>(new CommandDefinition("""
            SELECT r.email AS Email,r.commercial_name AS CompanyName FROM Management.inventory_alert_mail m
            JOIN Management.inventory_alert_recipients r ON r.tenant_id=m.tenant_id AND r.user_id=m.user_id
            WHERE m.id=@Id AND m.claim_id=@ClaimId AND m.status='PENDING' AND m.lease_until>now()
            AND EXISTS(SELECT 1 FROM Management.inventory_alerts a WHERE a.tenant_id=m.tenant_id)
            """,new {Id=id,ClaimId=claimId},cancellationToken:cancellationToken));
    }
    public async Task FinishAlertMail(Guid id,Guid claimId,bool sent,bool cancelled,CancellationToken cancellationToken)
    {
        using var c=await factory.CreateConnectionAsync();
        await c.ExecuteAsync(new CommandDefinition("""
            UPDATE Management.inventory_alert_mail SET status=CASE WHEN @Sent THEN 'SENT' WHEN @Cancelled THEN 'CANCELLED' WHEN attempts>=5 THEN 'FAILED' ELSE 'PENDING' END,
            completed_at=CASE WHEN @Sent OR @Cancelled OR attempts>=5 THEN now() END,
            next_attempt=now()+make_interval(mins=>attempts*5),claim_id=NULL,lease_until=NULL
            WHERE id=@Id AND claim_id=@ClaimId AND status='PENDING'
            """,new {Id=id,ClaimId=claimId,Sent=sent,Cancelled=cancelled},cancellationToken:cancellationToken));
    }
    public async Task<PagedRows<InventoryAlert>> Alerts(Guid tenant,int offset,int size)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var a=new {TenantId=tenant,Offset=offset,Size=size};
        var rows=(await c.QueryAsync<InventoryAlert>("""
            SELECT subject_id AS SubjectId,kind AS Kind,product_name AS ProductName,expiry::timestamp AS Expiry,last_seen AS LastSeen
            FROM Management.inventory_alerts WHERE tenant_id=@TenantId ORDER BY CASE kind WHEN 'EXPIRED' THEN 0 WHEN 'ZERO_STOCK' THEN 1 WHEN 'LOW_STOCK' THEN 2 ELSE 3 END,product_name,subject_id LIMIT @Size OFFSET @Offset
            """,a,tx)).ToArray();
        var total=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.inventory_alerts WHERE tenant_id=@TenantId",a,tx);
        tx.Commit();return new(rows,total);
    }
    public async Task<DocumentLogo?> Logo(Guid tenant,Guid? documentId=null)
    {
        using var c=await factory.CreateConnectionAsync();
        return documentId.HasValue
            ?await c.QuerySingleOrDefaultAsync<DocumentLogo>("SELECT logo_bytes AS Bytes,logo_width AS Width,logo_height AS Height FROM Management.commercial_documents WHERE tenant_id=@TenantId AND id=@Id AND logo_bytes IS NOT NULL",new {TenantId=tenant,Id=documentId})
            :await c.QuerySingleOrDefaultAsync<DocumentLogo>("SELECT logo_bytes AS Bytes,logo_width AS Width,logo_height AS Height FROM Management.commercial_branding WHERE tenant_id=@TenantId",new {TenantId=tenant});
    }
    public Task<OperationResult> SetLogo(Guid tenant,Guid actor,LogoInput input)=>Write(tenant,actor,input.OperationId,"CommercialLogo",input,["tenant.manage"],async(c,tx)=>{
        if(input.Bytes is null){await c.ExecuteAsync("DELETE FROM Management.commercial_branding WHERE tenant_id=@TenantId",new {TenantId=tenant},tx);return Ok(tenant);}
        if(DocumentLogo.Parse(input.Bytes) is not { } logo)return Bad("Utiliza una imagen JPEG RGB estándar de hasta 512 KB y 1200 x 1200 px.");
        await c.ExecuteAsync("""
            INSERT INTO Management.commercial_branding(tenant_id,logo_bytes,logo_width,logo_height) VALUES(@TenantId,@Bytes,@Width,@Height)
            ON CONFLICT(tenant_id) DO UPDATE SET logo_bytes=EXCLUDED.logo_bytes,logo_width=EXCLUDED.logo_width,logo_height=EXCLUDED.logo_height
            """,new {TenantId=tenant,logo.Bytes,logo.Width,logo.Height},tx);
        return Ok(tenant);
    });
    public async Task<DashboardOrderCounts> DashboardOrders(Guid tenant,DateOnly from,DateOnly to)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.QuerySingleAsync<DashboardOrderCounts>("""
            SELECT count(*) FILTER (WHERE created_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid'
                AND created_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid' AND status<>'CANCELLED')::int AS PeriodOrders,
                count(*) FILTER (WHERE status IN ('RESERVED','PREPARED','PARTIAL'))::int AS PendingOrders
            FROM Management.commercial_orders WHERE tenant_id=@TenantId
            """,new {TenantId=tenant,From=from.ToDateTime(TimeOnly.MinValue),Until=to.AddDays(1).ToDateTime(TimeOnly.MinValue)});
    }
    public async Task<DashboardInventoryCounts> DashboardInventory(Guid tenant)
    {
        using var c=await factory.CreateConnectionAsync();
        return await c.QuerySingleAsync<DashboardInventoryCounts>("""
            SELECT count(*) FILTER (WHERE kind IN ('ZERO_STOCK','LOW_STOCK'))::int AS LowStock,
                count(*) FILTER (WHERE kind='EXPIRING')::int AS Expiring,
                count(*) FILTER (WHERE kind='EXPIRED')::int AS Expired
            FROM Management.inventory_alerts WHERE tenant_id=@TenantId
            """,new {TenantId=tenant});
    }
    public async Task<SalesDashboard> Dashboard(Guid tenant,DateOnly from,DateOnly to,string? group=null)
    {
        using var c=await factory.CreateConnectionAsync();
        using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var a=new {TenantId=tenant,From=from.ToDateTime(TimeOnly.MinValue),Until=to.AddDays(1).ToDateTime(TimeOnly.MinValue),Grouping=group??(to.DayNumber-from.DayNumber>31?"month":"day")};
        var points=(await c.QueryAsync<SalesPoint>("""
            WITH sales AS (
              SELECT date_trunc(@Grouping,issued_at AT TIME ZONE 'Europe/Madrid') AS period,
                sum(net) AS net,sum(total) AS total,count(*) FILTER (WHERE original_id IS NULL)::int AS deliveries
              FROM Management.commercial_documents WHERE tenant_id=@TenantId
                AND issued_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid' AND issued_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid' GROUP BY 1
            ), payments AS (
              SELECT date_trunc(@Grouping,collected_at AT TIME ZONE 'Europe/Madrid') AS period,
                sum(amount) AS collected
              FROM Management.commercial_collections WHERE tenant_id=@TenantId
                AND collected_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid' AND collected_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid' GROUP BY 1
            )
            SELECT coalesce(s.period,p.period) AS Period,coalesce(s.net,0) AS Net,coalesce(s.total,0) AS Total,coalesce(p.collected,0) AS Collected,
              coalesce(s.deliveries,0) AS Deliveries FROM sales s FULL JOIN payments p ON p.period=s.period ORDER BY 1
            """,a,tx)).ToArray();
        var top=(await c.QueryAsync<SalesRanking>("""
            SELECT l.product_name AS Name,sum(l.net) AS Net
            FROM Management.commercial_document_lines l JOIN Management.commercial_documents d ON d.tenant_id=l.tenant_id AND d.id=l.document_id
            WHERE d.tenant_id=@TenantId AND d.issued_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid' AND d.issued_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid'
            GROUP BY l.product_name ORDER BY sum(l.net) DESC,l.product_name LIMIT 5
            """,a,tx)).ToArray();
        tx.Commit();return new(points,top);
    }
    public async Task<PagedRows<ProductSalesRank>> ProductSales(Guid tenant,DateOnly from,DateOnly to,string search,string category,string sort,string? unit,int offset,int pageSize)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var a=new {TenantId=tenant,From=from.ToDateTime(TimeOnly.MinValue),Until=to.AddDays(1).ToDateTime(TimeOnly.MinValue),Search=search,Category=category,Unit=unit,Offset=offset,PageSize=pageSize,Sort=sort};
        const string grouped="""
            FROM Management.commercial_document_lines l
            JOIN Management.commercial_documents d ON d.id=l.document_id AND d.tenant_id=l.tenant_id
            JOIN Management.commercial_order_lines o ON o.id=l.order_line_id AND o.tenant_id=l.tenant_id
            WHERE l.tenant_id=@TenantId AND d.issued_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid'
            AND d.issued_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid'
            AND (@Search='' OR strpos(lower(l.product_name),lower(@Search))>0 OR strpos(lower(coalesce(l.sku,'')),lower(@Search))>0)
            AND (@Category='' OR strpos(lower(coalesce(l.category_name,'')),lower(@Category))>0)
            AND (CAST(@Unit AS text) IS NULL OR l.unit_code=@Unit)
            GROUP BY o.product_id,l.product_name,l.sku,l.category_name,l.unit_code
            """;
        var total=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM (SELECT o.product_id "+grouped+") q",a,tx);
        var rows=(await c.QueryAsync<ProductSalesRank>("SELECT o.product_id AS ProductId,l.product_name AS Name,l.sku AS Sku,l.category_name AS Category,l.unit_code AS Unit,sum(l.base_quantity) AS Quantity,sum(l.net) AS Net "+grouped+
            " ORDER BY CASE WHEN @Sort='quantity' THEN sum(l.base_quantity) ELSE sum(l.net) END DESC,l.product_name,o.product_id,l.unit_code,l.sku,l.category_name LIMIT @PageSize OFFSET @Offset",a,tx)).ToArray();
        tx.Commit();return new(rows,total);
    }
    public async Task<CommercialPaymentReport> PaymentReport(Guid tenant,DateOnly from,DateOnly to)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var a=new {TenantId=tenant,From=from.ToDateTime(TimeOnly.MinValue),Until=to.AddDays(1).ToDateTime(TimeOnly.MinValue)};
        var methods=(await c.QueryAsync<PaymentMethodTotal>("""
            SELECT method AS Method,sum(amount) AS Amount,count(*)::int AS Count FROM Management.commercial_collections
            WHERE tenant_id=@TenantId AND collected_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid'
            AND collected_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid' GROUP BY method ORDER BY sum(amount) DESC,method
            """,a,tx)).ToArray();
        var outstanding=await c.ExecuteScalarAsync<decimal>("""
            SELECT coalesce(sum(greatest(d.total-coalesce(p.amount,0),0)),0)
            FROM Management.commercial_documents d LEFT JOIN (
                SELECT document_id,sum(amount) AS amount FROM Management.commercial_collections WHERE tenant_id=@TenantId GROUP BY document_id
            ) p ON p.document_id=d.id
            WHERE d.tenant_id=@TenantId AND d.original_id IS NULL
            AND NOT EXISTS(SELECT 1 FROM Management.commercial_documents r WHERE r.tenant_id=d.tenant_id AND r.original_id=d.id)
            """,a,tx);
        tx.Commit();return new(methods,outstanding);
    }
    public async Task<ReportData?> Report(Guid tenant,DateOnly from,DateOnly to,string status,bool management=false,bool inventory=false,bool suppliers=false)
    {
        using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);
        var a=new {TenantId=tenant,From=from.ToDateTime(TimeOnly.MinValue),Until=to.AddDays(1).ToDateTime(TimeOnly.MinValue),Status=status};
        const string filter="""
            WHERE tenant_id=@TenantId AND issued_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid'
            AND issued_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid'
            AND (@Status='all' OR
                (@Status='returned' AND (original_id IS NOT NULL OR EXISTS(SELECT 1 FROM Management.commercial_documents r WHERE r.tenant_id=d.tenant_id AND r.original_id=d.id))) OR
                (@Status IN ('paid','pending') AND original_id IS NULL AND NOT EXISTS(SELECT 1 FROM Management.commercial_documents r WHERE r.tenant_id=d.tenant_id AND r.original_id=d.id)
                 AND (total=coalesce((SELECT sum(p.amount) FROM Management.commercial_collections p WHERE p.tenant_id=d.tenant_id AND p.document_id=d.id),0))=(@Status='paid')))
            """;
        var docs=(await c.QueryAsync<DocumentRow>(DocFields+" d "+filter+" ORDER BY issued_at,id LIMIT 5001",a,tx)).ToArray();
        if(docs.Length>5000)return null;
        var ids=docs.Select(d=>d.Id).ToArray();
        // Limit response size without silently truncating details.
        var count=await c.ExecuteScalarAsync<int>("SELECT count(*)::int FROM Management.commercial_document_lines WHERE tenant_id=@TenantId AND document_id=ANY(@Ids)",new {TenantId=tenant,Ids=ids},tx);
        if(count>20000)return null;
        var lines=(await c.QueryAsync<DocumentLine>(DocLineFields+" WHERE tenant_id=@TenantId AND document_id=ANY(@Ids) ORDER BY id",new {TenantId=tenant,Ids=ids},tx)).ToArray();
        if(lines.Select(l=>l.TaxRate).Distinct().Count()>100)return null;
        var lineIds=lines.Select(l=>l.Id).ToArray();
        var refs=(await c.QueryAsync<(Guid Id,Guid DocumentId)>("SELECT id AS Id,document_id AS DocumentId FROM Management.commercial_document_lines WHERE tenant_id=@TenantId AND id=ANY(@Ids)",new {TenantId=tenant,Ids=lineIds},tx)).ToDictionary(x=>x.Id,x=>x.DocumentId);
        var lots=(await c.QueryAsync<DocumentLot>(DocLotFields+" WHERE tenant_id=@TenantId AND document_line_id=ANY(@Ids)",new {TenantId=tenant,Ids=lineIds},tx)).ToLookup(x=>x.DocumentLineId);
        var productIds=management?(await c.QueryAsync<(Guid Id,Guid ProductId)>("""
            SELECT l.id AS Id,o.product_id AS ProductId FROM Management.commercial_document_lines l
            JOIN Management.commercial_order_lines o ON o.id=l.order_line_id AND o.tenant_id=l.tenant_id
            WHERE l.tenant_id=@TenantId AND l.id=ANY(@Ids)
            """,new {TenantId=tenant,Ids=lineIds},tx)).ToDictionary(x=>x.Id,x=>x.ProductId):new Dictionary<Guid,Guid>();
        var export=lines.Select(l=>new DocumentLineExport(refs[l.Id],l,string.Join(" | ",lots[l.Id].Select(x=>$"{(x.LotCode.Length==0?"Sin código de lote":x.LotCode)} ({x.BaseQuantity}, {x.ExpiresOn:yyyy-MM-dd})")),productIds.TryGetValue(l.Id,out var productId)?productId:null)).ToArray();
        var payments=(await c.QueryAsync<DocumentPaymentExport>("""
            SELECT d.id AS DocumentId,coalesce(sum(p.amount),0) AS Collected,
             CASE WHEN d.original_id IS NOT NULL OR EXISTS(SELECT 1 FROM Management.commercial_documents r WHERE r.tenant_id=d.tenant_id AND r.original_id=d.id) THEN 0 ELSE d.total-coalesce(sum(p.amount),0) END AS Pending,
             coalesce(string_agg(DISTINCT p.method,', '),'') AS Methods,
             (d.original_id IS NOT NULL OR EXISTS(SELECT 1 FROM Management.commercial_documents r WHERE r.tenant_id=d.tenant_id AND r.original_id=d.id)) AS Returned
            FROM Management.commercial_documents d LEFT JOIN Management.commercial_collections p ON p.tenant_id=d.tenant_id AND p.document_id=d.id
            WHERE d.tenant_id=@TenantId AND d.id=ANY(@Ids) GROUP BY d.id,d.tenant_id,d.original_id,d.total
            """,new {TenantId=tenant,Ids=ids},tx)).ToArray();
        ManagementExportData? extra=null;
        if(management)
        {
            // Period of payments is independent of document issue date. All queries share this snapshot.
            var collected=(await c.QueryAsync<ReportPaymentRow>("""
                SELECT p.id AS Id,d.series||'-'||d.year||'-'||lpad(d.number::text,greatest(6,length(d.number::text)),'0') AS Reference,
                    d.receiver_name AS Customer,d.receiver_tax_id AS TaxId,p.amount AS Amount,p.method AS Method,
                    p.reference AS PaymentReference,p.collected_at AS CollectedAt
                FROM Management.commercial_collections p JOIN Management.commercial_documents d ON d.id=p.document_id AND d.tenant_id=p.tenant_id
                WHERE p.tenant_id=@TenantId AND p.collected_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid'
                    AND p.collected_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid'
                ORDER BY p.collected_at,p.id LIMIT 20001
                """,a,tx)).ToArray();
            if(collected.Length>20000)return null;
            var outstanding=await c.ExecuteScalarAsync<decimal>("""
                SELECT coalesce(sum(greatest(d.total-coalesce(p.amount,0),0)),0)
                FROM Management.commercial_documents d LEFT JOIN (
                    SELECT document_id,sum(amount) AS amount FROM Management.commercial_collections WHERE tenant_id=@TenantId GROUP BY document_id
                ) p ON p.document_id=d.id WHERE d.tenant_id=@TenantId AND d.original_id IS NULL
                AND NOT EXISTS(SELECT 1 FROM Management.commercial_documents r WHERE r.tenant_id=d.tenant_id AND r.original_id=d.id)
                """,a,tx);
            var company=await c.ExecuteScalarAsync<string>("SELECT commercial_name FROM Management.tenants WHERE id=@TenantId",a,tx);
            var asOf=await c.ExecuteScalarAsync<DateTime>("SELECT now()",transaction:tx);
            StockProduct[] stock=[];StockLot[] stockLots=[];InventoryReceiptRow[] receipts=[];
            if(inventory)
            {
                stock=(await c.QueryAsync<StockProduct>(ProductFields+" WHERE p.tenant_id=@TenantId"+ProductGroup+" ORDER BY p.name,p.id LIMIT 5001",a,tx)).ToArray();
                stockLots=(await c.QueryAsync<StockLot>(LotFields+" "+LotSource+" WHERE l.tenant_id=@TenantId ORDER BY p.name,l.expires_on NULLS LAST,l.id LIMIT 20001",a,tx)).ToArray();
                if(stock.Length>5000||stockLots.Length>20000)return null;
            }
            if(suppliers)
            {
                receipts=(await c.QueryAsync<InventoryReceiptRow>(ReceiptFields+"""
                     WHERE tenant_id=@TenantId AND status='CONFIRMED' AND confirmed_at>=CAST(@From AS timestamp) AT TIME ZONE 'Europe/Madrid'
                     AND confirmed_at<CAST(@Until AS timestamp) AT TIME ZONE 'Europe/Madrid' ORDER BY confirmed_at,id LIMIT 5001
                    """,a,tx)).ToArray();
                if(receipts.Length>5000)return null;
            }
            extra=new(company,asOf,collected,outstanding,stock,stockLots,receipts);
        }
        tx.Commit();return new(docs,export,payments,extra);
    }
}
