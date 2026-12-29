namespace ClickGest.Application.Features.Operations;

public sealed record StockProduct(Guid Id,string Name,string? Sku,string? UnitCode,bool IsActive,bool RequiresLot,bool RequiresExpiry,decimal OnHand,decimal Reserved,decimal Available);
public sealed record StockLot(Guid Id,Guid ProductId,string ProductName,string LotCode,DateTime? ExpiresOn,bool Blocked,decimal OnHand,decimal Reserved,decimal Available,bool ControlComplete,bool IsExpired,bool IsExpiring,bool ProductActive,string? UnitCode=null);
public sealed record StockMovement(Guid Id,string ProductName,string LotCode,string Kind,decimal Quantity,string Reason,DateTime CreatedAt,DateTime? ExpiresOn=null);
public sealed record OperationOption(Guid Id,string Name);
public sealed record OperationProduct(Guid Id,string Name,string UnitCode,decimal Price,decimal? TaxRate,bool RequiresLot=false,bool RequiresExpiry=false,string? Sku=null,decimal OnHand=0,decimal Reserved=0,decimal Available=0);
public sealed record OperationPresentation(Guid Id,Guid ProductId,string Name,decimal Factor,decimal Price);
public sealed record OperationOptions(OperationProduct[] Products,OperationPresentation[] Presentations,OperationOption[] Parties,bool HasMoreProducts=false);
public sealed record PagedRows<T>(T[] Rows,int Total);
public sealed record StockPage(string Warehouse,StockProduct[] Rows,int Total);
public sealed record InventoryPage(string Warehouse,StockProduct[] Products,StockLot[] Lots,StockMovement[] Movements,int Total);
public sealed record StockSettingsInput(Guid OperationId,Guid ProductId,bool RequiresLot,bool RequiresExpiry);
public sealed record ReceiveInput(Guid OperationId,Guid ProductId,Guid? PresentationId,Guid SupplierId,decimal Quantity,string? LotCode,DateOnly? ExpiresOn,string? Reference);
public sealed record AdjustInput(Guid OperationId,Guid LotId,decimal Quantity,string? Reason);
public sealed record BlockLotInput(Guid OperationId,Guid LotId,bool Blocked,string? Reason);
public sealed record OrderLineInput(Guid ProductId,Guid? PresentationId,decimal Quantity,decimal Discount=0,decimal SurchargeRate=0);
public sealed record SaveOrderDraftInput(Guid OperationId,Guid DraftId,int Version,Guid? ClientId,OrderLineInput[] Lines);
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
public sealed record DocumentRow(Guid Id,Guid OrderId,Guid? OriginalId,string Series,int Year,int Number,DateTime IssuedAt,string IssuerName,string IssuerTaxId,string IssuerAddress,string ReceiverName,string ReceiverTaxId,string ReceiverAddress,decimal Net,decimal Tax,decimal Surcharge,decimal Total);
public sealed record DocumentLine(Guid Id,Guid OrderLineId,string ProductName,string? Sku,string? CategoryName,string UnitCode,string? PresentationName,decimal Quantity,decimal BaseQuantity,decimal Price,decimal Discount,decimal TaxRate,decimal SurchargeRate,decimal Net,decimal Tax,decimal Surcharge,decimal Total);
public sealed record DocumentLot(Guid DocumentLineId,Guid LotId,string LotCode,DateTime? ExpiresOn,decimal BaseQuantity);
public sealed record DocumentDetails(DocumentRow Document,DocumentLine[] Lines,DocumentLot[] Lots);
public sealed record DocumentPage(DocumentRow[] Rows,int Total);
public sealed record CollectionInput(Guid OperationId,decimal Amount,string Method,string? Reference);
public sealed record CollectionRow(Guid Id,decimal Amount,string Method,string? Reference,DateTime CollectedAt);
public sealed record CollectionStatus(Guid DocumentId,decimal Total,decimal Collected,decimal Pending,bool Returned,CollectionRow[] Payments,int TotalPayments);
public sealed record ReportSummary(int PendingOrders,int ExpiringLots,decimal DeliveredTotal,decimal Collected,decimal Pending);
public sealed record ReportData(DocumentRow[] Documents,DocumentLineExport[] Lines,DocumentPaymentExport[] Payments);
public sealed record DocumentLineExport(Guid DocumentId,DocumentLine Line,string Lots);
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
 Task<DocumentPage> Documents(Guid tenant,int offset,int pageSize=50);
 Task<DocumentDetails?> Document(Guid tenant,Guid id);
 Task<OperationResult> Return(Guid tenant,Guid actor,Guid id,OrderActionInput input);
 Task<CollectionStatus?> Collections(Guid tenant,Guid id,int offset=0,int pageSize=50);
 Task<OperationResult> Collect(Guid tenant,Guid actor,Guid id,CollectionInput input);
 Task<ReportSummary> Summary(Guid tenant);
 Task<ReportData?> Report(Guid tenant,DateOnly from,DateOnly to,string status);
}
