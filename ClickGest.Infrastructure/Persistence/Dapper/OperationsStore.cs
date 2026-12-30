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

public sealed partial class OperationsStore : IOperationsStore
{
    private readonly IDbConnectionFactory factory;
    public OperationsStore(IDbConnectionFactory factory) => this.factory=factory;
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
    private sealed record Allocation(Guid LotId,decimal Reserved,string LotCode,DateTime? ExpiresOn,bool Blocked);
    private sealed record Names(string? IssuerName,string? IssuerTaxId,string? IssuerAddress,string? ReceiverName,string? ReceiverTaxId,string? ReceiverAddress,bool Anonymous=false,string? ExternalDocumentReference=null);
    private sealed record DocumentDraft(DocumentLine Line,DocumentLot[] Lots);
    private static OperationResult Bad(string message,int status=400)=>new(null,message,status);
    private static OperationResult Ok(Guid id)=>new(id,null);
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
    private static Task<Product?> FindItem(IDbConnection c,IDbTransaction tx,Guid tenant,Guid product)=>c.QuerySingleOrDefaultAsync<Product>("""
        SELECT p.id AS Id,p.name AS Name,p.sku AS Sku,cat.name AS CategoryName,p.unit_code AS UnitCode,p.base_price AS Price,p.tax_percentage AS TaxRate,
          coalesce(p.is_active,false) AS IsActive,coalesce(s.requires_lot,false) AS RequiresLot,coalesce(s.requires_expiry,false) AS RequiresExpiry
        FROM Management.products p LEFT JOIN Management.categories cat ON cat.id=p.category_id AND cat.tenant_id=p.tenant_id
        LEFT JOIN Management.inventory_settings s ON s.tenant_id=p.tenant_id AND s.product_id=p.id
        WHERE p.tenant_id=@TenantId AND p.id=@ProductId
        """,new {TenantId=tenant,ProductId=product},tx);
    private static Task<ProductPresentation?> FindFormat(IDbConnection c,IDbTransaction tx,Guid tenant,Guid product,Guid id)=>c.QuerySingleOrDefaultAsync<ProductPresentation>("""
        SELECT id AS Id,name AS Name,base_quantity AS Factor,price AS Price FROM Management.product_presentations
        WHERE tenant_id=@TenantId AND product_id=@ProductId AND id=@Id AND is_active
        """,new {TenantId=tenant,ProductId=product,Id=id},tx);
    private static Task Move(IDbConnection c,IDbTransaction tx,Guid tenant,Guid actor,Guid lot,decimal qty,string kind,string reason,Guid? supplier=null,Guid? reference=null)=>
        c.ExecuteAsync("""
        INSERT INTO Management.stock_movements(tenant_id,lot_id,actor_id,kind,quantity,reason,supplier_id,reference_id)
        VALUES(@TenantId,@LotId,@Actor,@Kind,@Quantity,@Reason,@Supplier,@Reference)
        """,new {TenantId=tenant,LotId=lot,Actor=actor,Kind=kind,Quantity=qty,Reason=reason,Supplier=supplier,Reference=reference},tx);
}
