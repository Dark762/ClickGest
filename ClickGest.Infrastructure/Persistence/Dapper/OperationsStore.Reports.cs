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
