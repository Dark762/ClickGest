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
    private static bool ValidSize(int size)=>size is >=1 and <=100;
    private static bool ValidQuery(string? search,int offset,int pageSize)=>ValidPage(offset)&&ValidSize(pageSize)&&(search?.Length??0)<=200;
    [HttpGet("inventory/alert-preferences"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> AlertPreferences()=>Ok(await store.AlertPreferences(tenant.TenantId));
    [HttpPost("inventory/alert-preferences"),Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy="tenant.manage")]
    public async Task<IActionResult> SetAlertPreferences(SaveAlertPreferences input)=>Result(await store.SetAlertPreferences(tenant.TenantId,tenant.UserId,input));
    [HttpGet("inventory/alerts"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Alerts(int offset=0,int pageSize=25)=>!ValidPage(offset)||!ValidSize(pageSize)?BadRequest():Ok(await store.Alerts(tenant.TenantId,offset,pageSize));
    [HttpGet("inventory/products"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Stock(string? search=null,int offset=0,int pageSize=25)=>!ValidQuery(search,offset,pageSize)?BadRequest():Ok(await store.Stock(tenant.TenantId,search?.Trim()??"",offset,pageSize));
    [HttpGet("inventory/lots"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Lots(string? search=null,int offset=0,int pageSize=25)=>!ValidQuery(search,offset,pageSize)?BadRequest():Ok(await store.Lots(tenant.TenantId,search?.Trim()??"",offset,pageSize));
    [HttpGet("inventory/movements"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Movements(string? search=null,int offset=0,int pageSize=25)=>!ValidQuery(search,offset,pageSize)?BadRequest():Ok(await store.Movements(tenant.TenantId,search?.Trim()??"",offset,pageSize));
    [HttpGet("inventory"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Inventory(string? search=null,int offset=0)=>!ValidPage(offset)||(search?.Length??0)>200?BadRequest():Ok(await store.Inventory(tenant.TenantId,search?.Trim()??"",offset));
    [HttpGet("receipt-options"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    public async Task<IActionResult> ReceiptOptions(string? search=null,int offset=0)=>!ValidPage(offset)||(search?.Length??0)>200?BadRequest():Ok(await store.Options(tenant.TenantId,true,search?.Trim()??"",offset));
    [HttpPost("inventory/settings"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Configure(StockSettingsInput input)=>Result(await store.Configure(tenant.TenantId,tenant.UserId,input));
    [HttpPost("inventory/receipts"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    public async Task<IActionResult> Receive(ReceiveInput input)=>Result(await store.Receive(tenant.TenantId,tenant.UserId,input));
    [Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpGet("inventory/receipt-documents")]
    public async Task<IActionResult> Receipts(string? search=null,int offset=0,int pageSize=25)=>!ValidQuery(search,offset,pageSize)?BadRequest():Ok(await store.Receipts(tenant.TenantId,tenant.UserId,search?.Trim()??"",offset,pageSize));
    [Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpGet("inventory/receipt-documents/{id:guid}")]
    public async Task<IActionResult> ReceiptDetails(Guid id)=>await store.ReceiptDetails(tenant.TenantId,tenant.UserId,id) is { } result?Ok(result):NotFound();
    [Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpPost("inventory/receipt-documents/save")]
    public async Task<IActionResult> SaveReceipt(ReceiptInput input)=>Result(await store.SaveReceipt(tenant.TenantId,tenant.UserId,input,false));
    [Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpPost("inventory/receipt-documents/confirm")]
    public async Task<IActionResult> ConfirmReceipt(ReceiptInput input)=>Result(await store.SaveReceipt(tenant.TenantId,tenant.UserId,input,true));
    [Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.SuppliersRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpPost("inventory/receipt-documents/{id:guid}/delete")]
    public async Task<IActionResult> DeleteReceipt(Guid id,OrderDraftActionInput input)=>Result(await store.DeleteReceipt(tenant.TenantId,tenant.UserId,id,input));
    [HttpPost("inventory/adjustments"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Adjust(AdjustInput input)=>Result(await store.Adjust(tenant.TenantId,tenant.UserId,input));
    [HttpPost("inventory/lots/state"),Authorize(Policy=PermissionCodes.InventoryManage),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> Block(BlockLotInput input)=>Result(await store.Block(tenant.TenantId,tenant.UserId,input));
    [HttpGet("order-options"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    public async Task<IActionResult> OrderOptions(string? search=null,int offset=0)=>!ValidPage(offset)||(search?.Length??0)>200?BadRequest():Ok(await store.Options(tenant.TenantId,false,search?.Trim()??"",offset));
    [Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpGet("order-drafts")]
    public async Task<IActionResult> OrderDrafts(int offset=0,int pageSize=25)=>!ValidPage(offset)||!ValidSize(pageSize)?BadRequest():Ok(await store.OrderDrafts(tenant.TenantId,tenant.UserId,offset,pageSize));
    [Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpGet("order-drafts/{id:guid}")]
    public async Task<IActionResult> OrderDraft(Guid id)=>await store.OrderDraft(tenant.TenantId,tenant.UserId,id) is { } result?Ok(result):NotFound();
    [Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpPost("order-drafts/save")]
    public async Task<IActionResult> SaveOrderDraft(SaveOrderDraftInput input)=>Result(await store.SaveOrderDraft(tenant.TenantId,tenant.UserId,input));
    [Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpPost("order-drafts/{id:guid}/delete")]
    public async Task<IActionResult> DeleteOrderDraft(Guid id,OrderDraftActionInput input)=>Result(await store.DeleteOrderDraft(tenant.TenantId,tenant.UserId,id,input));
    [Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead)]
    [HttpPost("order-drafts/{id:guid}/confirm")]
    public async Task<IActionResult> ConfirmOrderDraft(Guid id,OrderDraftActionInput input)=>Result(await store.ConfirmOrderDraft(tenant.TenantId,tenant.UserId,id,input));
    [HttpPost("order-drafts/{id:guid}/direct-sale"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.ClientsRead),Authorize(Policy=PermissionCodes.CatalogRead),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.DeliveryNotesManage),Authorize(Policy=PermissionCodes.CollectionsRead),Authorize(Policy=PermissionCodes.CollectionsManage)]
    public async Task<IActionResult> DirectSale(Guid id,DirectSaleInput input)=>Result(await store.DirectSale(tenant.TenantId,tenant.UserId,id,input));
    [HttpGet("orders"),Authorize(Policy=PermissionCodes.OrdersRead)]
    public async Task<IActionResult> Orders(int offset=0,int pageSize=50)=>!ValidPage(offset)||!ValidSize(pageSize)?BadRequest():Ok(await store.Orders(tenant.TenantId,offset,pageSize));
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
    public async Task<IActionResult> Documents(int offset=0,int pageSize=50)=>!ValidPage(offset)||!ValidSize(pageSize)?BadRequest():Ok(await store.Documents(tenant.TenantId,offset,pageSize));
    [HttpGet("documents/with-collections"),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> DocumentsWithCollections(int offset=0,int pageSize=50)=>!ValidPage(offset)||!ValidSize(pageSize)?BadRequest():Ok(await store.Documents(tenant.TenantId,offset,pageSize,true));
    [HttpGet("documents/{id:guid}"),Authorize(Policy=PermissionCodes.DeliveryNotesRead)]
    public async Task<IActionResult> Document(Guid id)=>await store.Document(tenant.TenantId,id) is { } result?Ok(result):NotFound();
    [HttpPost("documents/{id:guid}/return"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.DeliveryNotesManage)]
    public async Task<IActionResult> Return(Guid id,OrderActionInput input)=>Result(await store.Return(tenant.TenantId,tenant.UserId,id,input));

    [HttpPost("documents/{id:guid}/partial-return"),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.OrdersManage),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.DeliveryNotesManage),Authorize(Policy=PermissionCodes.CollectionsRead),Authorize(Policy=PermissionCodes.CollectionsManage)]
    public async Task<IActionResult> PartialReturn(Guid id,PartialReturnInput input)=>Result(await store.PartialReturn(tenant.TenantId,tenant.UserId,id,input));
    [HttpGet("documents/{id:guid}/pdf"),Authorize(Policy=PermissionCodes.DeliveryNotesRead)]
    public async Task<IActionResult> Pdf(Guid id)
    {
        if(await store.Document(tenant.TenantId,id) is not { } doc)return NotFound();
        return File(CommercialFiles.Pdf(doc,await store.Logo(tenant.TenantId,id)),"application/pdf",$"{doc.Document.Series}-{doc.Document.Year}-{doc.Document.Number:D6}.pdf");
    }
    [HttpGet("documents/{id:guid}/collections"),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> Collections(Guid id,int offset=0,int pageSize=50)=>!ValidPage(offset)||!ValidSize(pageSize)?BadRequest():await store.Collections(tenant.TenantId,id,offset,pageSize) is { } result?Ok(result):NotFound();
    [HttpPost("documents/{id:guid}/collections"),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead),Authorize(Policy=PermissionCodes.CollectionsManage)]
    public async Task<IActionResult> Collect(Guid id,CollectionInput input)=>Result(await store.Collect(tenant.TenantId,tenant.UserId,id,input));
    [HttpGet("summary"),Authorize(Policy=PermissionCodes.ReportsRead),Authorize(Policy=PermissionCodes.OrdersRead),Authorize(Policy=PermissionCodes.InventoryRead),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> Summary()=>Ok(await store.Summary(tenant.TenantId));
    [HttpGet("branding"),Authorize(Policy="tenant.manage")]
    public async Task<IActionResult> Branding()=>Ok(new { Logo=await store.Logo(tenant.TenantId) });
    [HttpPost("branding"),Authorize(Policy="tenant.manage"),RequestSizeLimit(800_000)]
    public async Task<IActionResult> Branding(LogoInput input)=>Result(await store.SetLogo(tenant.TenantId,tenant.UserId,input));
    [HttpGet("dashboard"),Authorize(Policy=PermissionCodes.ReportsRead),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> Dashboard(DateOnly from,DateOnly to,string? group=null)
        =>!ValidDashboardRange(from,to)||group is not (null or "hour" or "day" or "month")||group=="hour"&&from!=to?BadRequest():Ok(await store.Dashboard(tenant.TenantId,from,to,group));
    private static bool ValidDashboardRange(DateOnly from,DateOnly to)=>from.Year>=2000&&to!=DateOnly.MaxValue&&to>=from&&to.DayNumber-from.DayNumber<=366;
    [HttpGet("dashboard/orders"),Authorize(Policy=PermissionCodes.OrdersRead)]
    public async Task<IActionResult> DashboardOrders(DateOnly from,DateOnly to)
        =>!ValidDashboardRange(from,to)?BadRequest():Ok(await store.DashboardOrders(tenant.TenantId,from,to));
    [HttpGet("dashboard/inventory"),Authorize(Policy=PermissionCodes.InventoryRead)]
    public async Task<IActionResult> DashboardInventory()=>Ok(await store.DashboardInventory(tenant.TenantId));
    [HttpGet("reports/products"),Authorize(Policy=PermissionCodes.ReportsRead),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> ProductSales(DateOnly from,DateOnly to,string search="",string category="",string sort="net",string? unit=null,int offset=0,int pageSize=10)
        =>!ValidDashboardRange(from,to)||!ValidPage(offset)||!ValidSize(pageSize)||(search?.Length??0)>200||(category?.Length??0)>200
            ||sort is not ("net" or "quantity")||unit is not (null or "unit" or "box" or "pack" or "bottle" or "pallet" or "kg" or "g" or "l" or "ml" or "m")
            ||sort=="quantity"&&unit is null?BadRequest():Ok(await store.ProductSales(tenant.TenantId,from,to,search?.Trim()??"",category?.Trim()??"",sort,unit,offset,pageSize));
    [HttpGet("reports/payments"),Authorize(Policy=PermissionCodes.ReportsRead),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> PaymentReport(DateOnly from,DateOnly to)
        =>!ValidDashboardRange(from,to)?BadRequest():Ok(await store.PaymentReport(tenant.TenantId,from,to));
    [HttpGet("reports/export"),Authorize(Policy=PermissionCodes.ReportsRead),Authorize(Policy=PermissionCodes.ReportsExport),Authorize(Policy=PermissionCodes.DeliveryNotesRead),Authorize(Policy=PermissionCodes.CollectionsRead)]
    public async Task<IActionResult> ManagementExport(DateOnly from,DateOnly to,string format="xlsx",string? sections=null)
    {
        if(!ValidDashboardRange(from,to)||to>DateOnly.FromDateTime(ClickGest.Shared.Time.BusinessTime.Today)||format is not ("xlsx" or "data" or "pdf")||(sections?.Length??0)>200)return BadRequest();
        var selected=(sections??ManagementReportFiles.DefaultSections).Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
        if(selected.Count==0||selected.Any(x=>!ManagementReportFiles.AllowedSections.Contains(x)))return BadRequest();
        if(format=="data")selected.Remove("dashboard");
        if(format=="pdf"){selected.Remove("documents");selected.Remove("lines");}
        if(selected.Count==0)return BadRequest();
        var inventory=selected.Contains("inventory");var suppliers=selected.Contains("suppliers");
        if((inventory||suppliers)&&!tenant.Permissions.Contains(PermissionCodes.InventoryRead)||suppliers&&!tenant.Permissions.Contains(PermissionCodes.SuppliersRead))return Forbid();
        var rows=await store.Report(tenant.TenantId,from,to,"all",management:true,inventory:inventory,suppliers:suppliers);
        if(rows is null)return BadRequest(new ProblemDetails{Title="El informe supera el límite de registros. Reduce el período o retira inventario/proveedores."});
        if(format=="pdf")return File(ManagementReportFiles.Pdf(rows,from,to,selected,await store.Logo(tenant.TenantId)),"application/pdf",$"clickgest-informe-{from:yyyyMMdd}-{to:yyyyMMdd}.pdf");
        return File(ManagementReportFiles.Excel(rows,from,to,selected,format=="xlsx"&&selected.Contains("dashboard")),"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",$"clickgest-{(format=="data"?"datos":"informe")}-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx");
    }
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
