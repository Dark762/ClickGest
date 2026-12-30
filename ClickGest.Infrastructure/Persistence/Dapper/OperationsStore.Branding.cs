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
}
