namespace ClickGest.Application.Features.Operations;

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
