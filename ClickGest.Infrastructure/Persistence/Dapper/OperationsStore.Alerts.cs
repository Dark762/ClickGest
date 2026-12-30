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
}
