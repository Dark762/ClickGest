using ClickGest.Application.Common;
using ClickGest.Application.Features.Operations;
using ClickGest.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClickGest.API.Controllers;

[ApiController,Authorize,Route("api/tenant/operations")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class OperationsController(ITenantContext tenant,IOperationsStore store):ControllerBase
{
    private IActionResult Result(OperationResult r)=>r.Error is null?Ok(new { Id=r.Id }):StatusCode(r.Status,new ProblemDetails{Title=r.Error});
    private static bool ValidPage(int offset)=>offset>=0&&offset<=1_000_000;
    [HttpGet("inventory"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Inventory(string? search=null,int offset=0)=>!ValidPage(offset)||(search?.Length??0)>200?BadRequest():Ok(await store.Inventory(tenant.TenantId,search?.Trim()??"",offset));
    [HttpGet("receipt-options"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    public async Task<IActionResult> ReceiptOptions(string? search=null,int offset=0)=>!ValidPage(offset)||(search?.Length??0)>200?BadRequest():Ok(await store.Options(tenant.TenantId,true,search?.Trim()??"",offset));
    [HttpPost("inventory/settings"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Configure(StockSettingsInput input)=>Result(await store.Configure(tenant.TenantId,tenant.UserId,input));
    [HttpPost("inventory/receipts"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    public async Task<IActionResult> Receive(ReceiveInput input)=>Result(await store.Receive(tenant.TenantId,tenant.UserId,input));
    [HttpPost("inventory/adjustments"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Adjust(AdjustInput input)=>Result(await store.Adjust(tenant.TenantId,tenant.UserId,input));
    [HttpPost("inventory/lots/state"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Block(BlockLotInput input)=>Result(await store.Block(tenant.TenantId,tenant.UserId,input));
    [HttpGet("order-options"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    public async Task<IActionResult> OrderOptions(string? search=null,int offset=0)=>!ValidPage(offset)||(search?.Length??0)>200?BadRequest():Ok(await store.Options(tenant.TenantId,false,search?.Trim()??"",offset));
    [HttpGet("orders"),Authorize(Policy=PermissionCodes.OrdersRead)]
    public async Task<IActionResult> Orders(int offset=0)=>!ValidPage(offset)?BadRequest():Ok(await store.Orders(tenant.TenantId,offset));
    [HttpGet("orders/{id:guid}"),Authorize(Policy=PermissionCodes.OrdersRead)]
    public async Task<IActionResult> Order(Guid id)=>await store.Order(tenant.TenantId,id) is { } result?Ok(result):NotFound();
    [HttpPost("orders"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    public async Task<IActionResult> CreateOrder(CreateOrderInput input)=>Result(await store.CreateOrder(tenant.TenantId,tenant.UserId,input));
    [HttpPost("orders/{id:guid}/prepare"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage)]
    public async Task<IActionResult> Prepare(Guid id,OrderActionInput input)=>Result(await store.Prepare(tenant.TenantId,tenant.UserId,id,input));
    [HttpPost("orders/{id:guid}/cancel"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage)]
    public async Task<IActionResult> Cancel(Guid id,OrderActionInput input)=>Result(await store.Cancel(tenant.TenantId,tenant.UserId,id,input));
    [HttpPost("orders/{id:guid}/deliver"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.DeliveryNotesManage)]
    public async Task<IActionResult> Deliver(Guid id,DeliverInput input)=>Result(await store.Deliver(tenant.TenantId,tenant.UserId,id,input));
    [HttpGet("documents"),Authorize(Policy=PermissionCodes.DeliveryNotesRead)]
    public async Task<IActionResult> Documents(int offset=0)=>!ValidPage(offset)?BadRequest():Ok(await store.Documents(tenant.TenantId,offset));
    [HttpGet("documents/{id:guid}"),Authorize(Policy=PermissionCodes.DeliveryNotesRead)]
    public async Task<IActionResult> Document(Guid id)=>await store.Document(tenant.TenantId,id) is { } result?Ok(result):NotFound();
    [HttpPost("documents/{id:guid}/return"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.DeliveryNotesManage)]
    public async Task<IActionResult> Return(Guid id,OrderActionInput input)=>Result(await store.Return(tenant.TenantId,tenant.UserId,id,input));
    [HttpGet("documents/{id:guid}/pdf"),Authorize(Policy=PermissionCodes.DeliveryNotesRead)]
    public async Task<IActionResult> Pdf(Guid id)
    {
        if(await store.Document(tenant.TenantId,id) is not { } doc)return NotFound();
        return File(CommercialFiles.Pdf(doc),"application/pdf",$"{doc.Document.Series}-{doc.Document.Year}-{doc.Document.Number:D6}.pdf");
    }
    [HttpGet("documents/{id:guid}/collections"),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> Collections(Guid id)=>await store.Collections(tenant.TenantId,id) is { } result?Ok(result):NotFound();
    [HttpPost("documents/{id:guid}/collections"),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead),Authorize(Policy=PermissionCodes.CollectionsManage)]
    public async Task<IActionResult> Collect(Guid id,CollectionInput input)=>Result(await store.Collect(tenant.TenantId,tenant.UserId,id,input));
    [HttpGet("summary"),Authorize(Policy=PermissionCodes.ReportsRead),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> Summary()=>Ok(await store.Summary(tenant.TenantId));
    [HttpGet("export"),Authorize(Policy=PermissionCodes.ReportsRead),Authorize(Policy=PermissionCodes.ReportsExport),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> Export(DateOnly from,DateOnly to,string status="all",string format="xlsx")
    {
        if(from.Year<2000||to==DateOnly.MaxValue||to<from||to.DayNumber-from.DayNumber>366||status is not ("all" or "paid" or "pending" or "returned")||format is not ("xlsx" or "headers" or "lines"))return BadRequest();
        var rows=await store.Report(tenant.TenantId,from,to,status);
        if(rows is null)return BadRequest(new ProblemDetails{Title="Demasiados documentos o líneas. Reduce el rango de fechas."});
        var result=CommercialFiles.Export(tenant.TenantId,rows,format);
        return File(result.Bytes,result.Mime,result.Name);
    }
}
