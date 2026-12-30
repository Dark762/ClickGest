namespace ClickGest.Application.Features.Operations;

public sealed record StockProduct(Guid Id,string Name,string? Sku,string? UnitCode,bool IsActive,bool RequiresLot,bool RequiresExpiry,decimal OnHand,decimal Reserved,decimal Available,decimal MinimumAvailable=0);
public sealed record StockLot(Guid Id,Guid ProductId,string ProductName,string LotCode,DateTime? ExpiresOn,bool Blocked,decimal OnHand,decimal Reserved,decimal Available,bool ControlComplete,bool IsExpired,bool IsExpiring,bool ProductActive,string? UnitCode=null);
public sealed record StockMovement(Guid Id,string ProductName,string LotCode,string Kind,decimal Quantity,string Reason,DateTime CreatedAt,DateTime? ExpiresOn=null);
public sealed record OperationOption(Guid Id,string Name);
public sealed record OperationProduct(Guid Id,string Name,string UnitCode,decimal Price,decimal? TaxRate,bool RequiresLot=false,bool RequiresExpiry=false,string? Sku=null,decimal OnHand=0,decimal Reserved=0,decimal Available=0);
public sealed record OperationPresentation(Guid Id,Guid ProductId,string Name,decimal Factor,decimal Price);
public sealed record OperationOptions(OperationProduct[] Products,OperationPresentation[] Presentations,OperationOption[] Parties,bool HasMoreProducts=false);
public sealed record PagedRows<T>(T[] Rows,int Total);
public sealed record StockPage(string Warehouse,StockProduct[] Rows,int Total);
public sealed record InventoryPage(string Warehouse,StockProduct[] Products,StockLot[] Lots,StockMovement[] Movements,int Total);
public sealed record StockSettingsInput(Guid OperationId,Guid ProductId,bool RequiresLot,bool RequiresExpiry,decimal? MinimumAvailable=null);
public sealed record ReceiveInput(Guid OperationId,Guid ProductId,Guid? PresentationId,Guid SupplierId,decimal Quantity,string? LotCode,DateOnly? ExpiresOn,string? Reference);
public sealed record ReceiptLineInput(Guid ProductId,Guid? PresentationId,decimal Quantity,string? LotCode,DateOnly? ExpiresOn);
public sealed record ReceiptInput(Guid OperationId,Guid ReceiptId,int Version,Guid? SupplierId,string? Reference,ReceiptLineInput[] Lines,bool AllowRepeatedReference=false);
public sealed record ReceiptLine(ReceiptLineInput Input,string ProductName,string UnitCode,string? PresentationName,decimal Factor,decimal BaseQuantity,Guid? LotId=null);
public sealed record InventoryReceiptRow(Guid Id,string? SupplierName,string? Reference,string Status,int LineCount,int Version,DateTime UpdatedAt,DateTime? ConfirmedAt);
public sealed record InventoryReceiptDetails(InventoryReceiptRow Receipt,Guid? SupplierId,ReceiptLine[] Lines,bool AllowRepeatedReference);
public sealed record AdjustInput(Guid OperationId,Guid LotId,decimal Quantity,string? Reason);
public sealed record BlockLotInput(Guid OperationId,Guid LotId,bool Blocked,string? Reason);
public sealed record OrderLineInput(Guid ProductId,Guid? PresentationId,decimal Quantity,decimal Discount=0,decimal SurchargeRate=0);
public sealed record SaveOrderDraftInput(Guid OperationId,Guid DraftId,int Version,Guid? ClientId,OrderLineInput[] Lines);
public sealed record DirectSaleInput(Guid OperationId,int Version,string Method,string? Reference,bool Anonymous=false);
public sealed record OrderDraftActionInput(Guid OperationId,int Version);
public sealed record OrderDraftLine(OrderLineInput Input,string Name,string UnitCode,decimal Factor,decimal Price);
public sealed record OrderDraftRow(Guid Id,string? ClientName,int LineCount,int Version,DateTime UpdatedAt);
public sealed record OrderDraftDetails(OrderDraftRow Draft,Guid? ClientId,OrderDraftLine[] Lines,StockProduct[] Stock);
public sealed record CreateOrderInput(Guid OperationId,Guid ClientId,OrderLineInput[] Lines);
public sealed record OrderActionInput(Guid OperationId);
public sealed record DeliverLineInput(Guid LineId,decimal Quantity);
public sealed record DeliverInput(Guid OperationId,DeliverLineInput[] Lines);
public sealed record OrderRow(Guid Id,string ClientName,string Status,DateTime CreatedAt);
public sealed record OrderLine(Guid Id,Guid ProductId,string ProductName,string? Sku,string? CategoryName,string UnitCode,string? PresentationName,decimal Factor,decimal Quantity,decimal Delivered,decimal Price,decimal Discount,decimal TaxRate,decimal SurchargeRate);
public sealed record OrderAllocation(Guid LineId,string LotCode,DateTime? ExpiresOn,decimal Reserved);
public sealed record OrderDeliveryReadiness(string[] CompanyMissing,string[] ClientMissing)
{
    public bool Ready=>CompanyMissing.Length==0&&ClientMissing.Length==0;
}
public sealed record OrderDetails(OrderRow Order,OrderLine[] Lines,OrderAllocation[] Allocations,OrderDeliveryReadiness? DeliveryReadiness=null);
public sealed record OrderPage(OrderRow[] Rows,int Total);
public sealed record DocumentRow(Guid Id,Guid OrderId,Guid? OriginalId,string Series,int Year,int Number,DateTime IssuedAt,string IssuerName,string IssuerTaxId,string IssuerAddress,string ReceiverName,string ReceiverTaxId,string ReceiverAddress,decimal Net,decimal Tax,decimal Surcharge,decimal Total,string? ExternalDocumentReference=null);
public sealed record DocumentLine(Guid Id,Guid OrderLineId,string ProductName,string? Sku,string? CategoryName,string UnitCode,string? PresentationName,decimal Quantity,decimal BaseQuantity,decimal Price,decimal Discount,decimal TaxRate,decimal SurchargeRate,decimal Net,decimal Tax,decimal Surcharge,decimal Total);
public sealed record DocumentLot(Guid DocumentLineId,Guid LotId,string LotCode,DateTime? ExpiresOn,decimal BaseQuantity);
public sealed record DocumentDetails(DocumentRow Document,DocumentLine[] Lines,DocumentLot[] Lots);
public sealed record DocumentCollectionSummary(Guid DocumentId,decimal Collected,decimal Pending,bool Returned);
public sealed record DocumentPage(DocumentRow[] Rows,int Total,DocumentCollectionSummary[]? Collections=null);
public sealed record CollectionInput(Guid OperationId,decimal Amount,string Method,string? Reference);
public sealed record CollectionRow(Guid Id,decimal Amount,string Method,string? Reference,DateTime CollectedAt);
public sealed record CollectionStatus(Guid DocumentId,decimal Total,decimal Collected,decimal Pending,bool Returned,CollectionRow[] Payments,int TotalPayments);
public sealed record AlertPreferences(int ExpiryDays,bool EmailEnabled);
public sealed record SaveAlertPreferences(Guid OperationId,int ExpiryDays,bool EmailEnabled);
public sealed record InventoryAlert(Guid SubjectId,string Kind,string ProductName,DateTime? Expiry,DateTime LastSeen);
public sealed record SalesPoint(DateTime Period,decimal Net,decimal Total,decimal Collected,int Deliveries);
public sealed record SalesRanking(string Name,decimal Net);
public sealed record SalesDashboard(SalesPoint[] Points,SalesRanking[] TopProducts);
public sealed record ProductSalesRank(Guid ProductId,string Name,string? Sku,string? Category,string Unit,decimal Quantity,decimal Net);
public sealed record PaymentMethodTotal(string Method,decimal Amount,int Count);
public sealed record CommercialPaymentReport(PaymentMethodTotal[] Methods,decimal Outstanding);
public sealed record DashboardOrderCounts(int PeriodOrders,int PendingOrders);
public sealed record DashboardInventoryCounts(int LowStock,int Expiring,int Expired);
public sealed record ReportSummary(int PendingOrders,int ExpiringLots,decimal DeliveredTotal,decimal Collected,decimal Pending);
public sealed record ReportData(DocumentRow[] Documents,DocumentLineExport[] Lines,DocumentPaymentExport[] Payments,ManagementExportData? Management=null);
public sealed record ReportPaymentRow(Guid Id,string Reference,string Customer,string TaxId,decimal Amount,string Method,string? PaymentReference,DateTime CollectedAt);
public sealed record ManagementExportData(string Company,DateTime AsOf,ReportPaymentRow[] Payments,decimal Outstanding,StockProduct[] Stock,StockLot[] Lots,InventoryReceiptRow[] Receipts);
public sealed record DocumentLineExport(Guid DocumentId,DocumentLine Line,string Lots,Guid? ProductId=null);
public sealed record DocumentPaymentExport(Guid DocumentId,decimal Collected,decimal Pending,string Methods,bool Returned);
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
