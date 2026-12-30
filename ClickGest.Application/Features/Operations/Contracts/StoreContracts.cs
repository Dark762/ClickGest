namespace ClickGest.Application.Features.Operations;

public sealed record OperationResult(Guid? Id,string? Error,int Status=200);
public interface IOperationsStore
{
 Task<InventoryPage> Inventory(Guid tenant,string search,int offset);
 Task<StockPage> Stock(Guid tenant,string search,int offset,int pageSize);
 Task<PagedRows<StockLot>> Lots(Guid tenant,string search,int offset,int pageSize);
 Task<PagedRows<StockMovement>> Movements(Guid tenant,string search,int offset,int pageSize);
 Task<OperationOptions> Options(Guid tenant,bool suppliers,string search,int offset);
 Task<OperationResult> Configure(Guid tenant,Guid actor,StockSettingsInput input);
 Task<OperationResult> Receive(Guid tenant,Guid actor,ReceiveInput input);
 Task<PagedRows<InventoryReceiptRow>> Receipts(Guid tenant,Guid actor,string search,int offset,int size);
 Task<InventoryReceiptDetails?> ReceiptDetails(Guid tenant,Guid actor,Guid id);
 Task<OperationResult> SaveReceipt(Guid tenant,Guid actor,ReceiptInput input,bool confirm);
 Task<OperationResult> DeleteReceipt(Guid tenant,Guid actor,Guid id,OrderDraftActionInput input);
 Task<OperationResult> Adjust(Guid tenant,Guid actor,AdjustInput input);
 Task<OperationResult> Block(Guid tenant,Guid actor,BlockLotInput input);
 Task<PagedRows<OrderDraftRow>> OrderDrafts(Guid tenant,Guid actor,int offset,int size);
 Task<OrderDraftDetails?> OrderDraft(Guid tenant,Guid actor,Guid id);
 Task<OperationResult> SaveOrderDraft(Guid tenant,Guid actor,SaveOrderDraftInput input);
 Task<OperationResult> DeleteOrderDraft(Guid tenant,Guid actor,Guid id,OrderDraftActionInput input);
 Task<OperationResult> ConfirmOrderDraft(Guid tenant,Guid actor,Guid id,OrderDraftActionInput input);
 Task<OrderPage> Orders(Guid tenant,int offset,int pageSize=50);
 Task<OrderDetails?> Order(Guid tenant,Guid id);
 Task<OperationResult> CreateOrder(Guid tenant,Guid actor,CreateOrderInput input);
 Task<OperationResult> Prepare(Guid tenant,Guid actor,Guid id,OrderActionInput input);
 Task<OperationResult> Cancel(Guid tenant,Guid actor,Guid id,OrderActionInput input);
 Task<OperationResult> Deliver(Guid tenant,Guid actor,Guid id,DeliverInput input);
 Task<DocumentPage> Documents(Guid tenant,int offset,int pageSize=50,bool includeCollections=false);
 Task<DocumentDetails?> Document(Guid tenant,Guid id);
 Task<OperationResult> Return(Guid tenant,Guid actor,Guid id,OrderActionInput input);
 Task<OperationResult> PartialReturn(Guid tenant,Guid actor,Guid id,PartialReturnInput input);
 Task<CollectionStatus?> Collections(Guid tenant,Guid id,int offset=0,int pageSize=50);
 Task<OperationResult> Collect(Guid tenant,Guid actor,Guid id,CollectionInput input);
 Task<ReportSummary> Summary(Guid tenant);
 Task<DocumentLogo?> Logo(Guid tenant,Guid? documentId=null);
 Task<OperationResult> SetLogo(Guid tenant,Guid actor,LogoInput input);
 Task RefreshInventoryAlerts(CancellationToken cancellationToken);
 Task<AlertPreferences> AlertPreferences(Guid tenant);
 Task<OperationResult> SetAlertPreferences(Guid tenant,Guid actor,SaveAlertPreferences input);
 Task<AlertMailClaim?> ClaimAlertMail(CancellationToken cancellationToken);
 Task<AlertMailRecipient?> AlertMailRecipient( Guid id,Guid claimId,CancellationToken cancellationToken);
 Task FinishAlertMail(Guid id,Guid claimId,bool sent,bool cancelled,CancellationToken cancellationToken);
 Task<PagedRows<InventoryAlert>> Alerts(Guid tenant,int offset,int size);
 Task<SalesDashboard> Dashboard(Guid tenant,DateOnly from,DateOnly to,string? group=null);
 Task<PagedRows<ProductSalesRank>> ProductSales(Guid tenant,DateOnly from,DateOnly to,string search,string category,string sort,string? unit,int offset,int pageSize);
 Task<CommercialPaymentReport> PaymentReport(Guid tenant,DateOnly from,DateOnly to);
 Task<DashboardOrderCounts> DashboardOrders(Guid tenant,DateOnly from,DateOnly to);
 Task<DashboardInventoryCounts> DashboardInventory(Guid tenant);
 Task<OperationResult> DirectSale(Guid tenant,Guid actor,Guid id,DirectSaleInput input);
 Task<ReportData?> Report(Guid tenant,DateOnly from,DateOnly to,string status,bool management=false,bool inventory=false,bool suppliers=false);
}

public sealed record AlertMailClaim(Guid Id,Guid ClaimId);
public sealed record AlertMailRecipient(string Email,string CompanyName);
public interface IInventoryAlertMail
{
 bool IsConfigured {get;}
 Task SendAsync(string email,string companyName,CancellationToken cancellationToken);
}
