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
        var issuer=new DocumentParty(names?.IssuerName,names?.IssuerTaxId,names?.IssuerAddress);
        var receiver=new DocumentParty(names?.ReceiverName,names?.ReceiverTaxId,names?.ReceiverAddress);
        return new(issuer.MissingData(),receiver.MissingReceiverData(names?.Anonymous==true,names?.ExternalDocumentReference));
    }
    private static async Task<Guid> InsertDocument(IDbConnection c,IDbTransaction tx,Guid tenant,Guid order,Guid? original,Names names,DocumentDraft[] drafts)
    {
        var series=CommercialDocument.Series(original.HasValue,names.Anonymous);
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
        if(!new DomainOrder(id,await OrderState(c,tx,tenant,id)).CanDeliver)return Bad("Prepara primero el pedido.",409);
        if(!OperationCommandRules.ValidDelivery(input))return Bad("Indica cantidades de entrega válidas y sin duplicados.");
        var names=await PartyNames(c,tx,tenant,id);
        var readiness=DeliveryReadiness(names);
        if(names is null||!readiness.Ready)
            return Bad("No se puede emitir el albarán. "+(readiness.CompanyMissing.Length>0?"Empresa: "+string.Join(", ",readiness.CompanyMissing)+". ":"")+(readiness.ClientMissing.Length>0?"Cliente: "+string.Join(", ",readiness.ClientMissing)+".":""),409);
        var lines=(await c.QueryAsync<OrderLine>(OrderLineFields+" WHERE tenant_id=@TenantId AND order_id=@Id",new {TenantId=tenant,Id=id},tx)).ToDictionary(x=>x.Id);
        var date=await BusinessDate(c,tx);
        var drafts=new List<DocumentDraft>();
        foreach(var requested in input.Lines)
        {
            if(!lines.TryGetValue(requested.LineId,out var line)||!new OrderLineProgress(line.Id,line.Quantity,line.Delivered).CanDeliver(requested.Quantity))return Bad("Cantidad superior a la pendiente.",409);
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
                if(!DomainStockLot.IsUsable(allocation.ExpiresOn,allocation.Blocked,date))return Bad("El lote reservado ya no es apto. Cancela lo pendiente y reserva de nuevo.",409);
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
            var amounts=CommercialAmounts.ForDelivery(line.Delivered,requested.Quantity,line.Price,line.Discount,line.TaxRate,line.SurchargeRate);
            var output=new DocumentLine(docLine,line.Id,line.ProductName,line.Sku,line.CategoryName,line.UnitCode,line.PresentationName,requested.Quantity,requested.Quantity*line.Factor,line.Price,line.Discount,line.TaxRate,line.SurchargeRate,amounts.Net,amounts.Tax,amounts.Surcharge,amounts.Total);
            drafts.Add(new(output,docLots.ToArray()));
            await c.ExecuteAsync("UPDATE Management.commercial_order_lines SET delivered=@Next WHERE tenant_id=@TenantId AND id=@LineId",new {TenantId=tenant,LineId=line.Id,Next=next},tx);
        }
        var doc=await InsertDocument(c,tx,tenant,id,null,names,drafts.ToArray());
        var pending=await c.ExecuteScalarAsync<bool>("SELECT EXISTS(SELECT 1 FROM Management.commercial_order_lines WHERE tenant_id=@TenantId AND order_id=@Id AND delivered<quantity)",new {TenantId=tenant,Id=id},tx);
        await SetOrderState(c,tx,tenant,id,DomainOrder.DeliveryState(pending));return Ok(doc);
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
        var balance=new CommercialDocument(id,doc.Total,totals.Collected,returned);
        return new(id,balance.Total,balance.Collected,balance.Pending,balance.Returned,payments,totals.TotalPayments);
    }
    public async Task<CollectionStatus?> Collections(Guid tenant,Guid id,int offset=0,int pageSize=50)
    { using var c=await factory.CreateConnectionAsync();using var tx=c.BeginTransaction(IsolationLevel.RepeatableRead);var result=await GetCollections(c,tx,tenant,id,offset,pageSize);tx.Commit();return result; }
    public Task<OperationResult> Collect(Guid tenant,Guid actor,Guid id,CollectionInput input)=>Write(tenant,actor,input.OperationId,"DocumentCollection",new {id,input},CollectionPermissions,async(c,tx)=>{
        if(!CollectionPayment.Valid(input.Amount,input.Method,input.Reference))return Bad("Importe o medio de cobro no válido.");
        var status=await GetCollections(c,tx,tenant,id);
        if(status is null)return Bad("Documento no disponible.",404);
        if(!new CommercialDocument(id,status.Total,status.Collected,status.Returned).CanCollect(input.Amount))return Bad("No se puede cobrar más que el saldo pendiente.",409);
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
        if(status is null||!new CommercialDocument(id,status.Total,status.Collected,status.Returned).CanReturn)return Bad("Solo se admite devolución completa de un albarán sin cobros ni devolución anterior.",409);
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
            var reversed=new CommercialAmounts(line.Net,line.Tax,line.Surcharge).Reverse();
            drafts.Add(new(line with {Id=lid,Quantity=-line.Quantity,BaseQuantity=-line.BaseQuantity,Net=reversed.Net,Tax=reversed.Tax,Surcharge=reversed.Surcharge,Total=-line.Total},lots));
        }
        var d=original.Document;
        var names=new Names(d.IssuerName,d.IssuerTaxId,d.IssuerAddress,d.ReceiverName,d.ReceiverTaxId,d.ReceiverAddress,d.Series=="VTA",d.ExternalDocumentReference);
        return Ok(await InsertDocument(c,tx,tenant,d.OrderId,id,names,drafts.ToArray()));
    });
}
