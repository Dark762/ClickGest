namespace ClickGest.Application.Features.Operations;

public sealed record DocumentRow(Guid Id,Guid OrderId,Guid? OriginalId,string Series,int Year,int Number,DateTime IssuedAt,string IssuerName,string IssuerTaxId,string IssuerAddress,string ReceiverName,string ReceiverTaxId,string ReceiverAddress,decimal Net,decimal Tax,decimal Surcharge,decimal Total,string? ExternalDocumentReference=null);
public sealed record DocumentLine(Guid Id,Guid OrderLineId,string ProductName,string? Sku,string? CategoryName,string UnitCode,string? PresentationName,decimal Quantity,decimal BaseQuantity,decimal Price,decimal Discount,decimal TaxRate,decimal SurchargeRate,decimal Net,decimal Tax,decimal Surcharge,decimal Total);
public sealed record DocumentLot(Guid DocumentLineId,Guid LotId,string LotCode,DateTime? ExpiresOn,decimal BaseQuantity);
public sealed record DocumentDetails(DocumentRow Document,DocumentLine[] Lines,DocumentLot[] Lots,DocumentLot[]? ReturnableLots=null);
public sealed record DocumentCollectionSummary(Guid DocumentId,decimal Collected,decimal Pending,bool Returned);
public sealed record DocumentPage(DocumentRow[] Rows,int Total,DocumentCollectionSummary[]? Collections=null);
public sealed record CollectionInput(Guid OperationId,decimal Amount,string Method,string? Reference);
public sealed record CollectionRow(Guid Id,decimal Amount,string Method,string? Reference,DateTime CollectedAt);
public sealed record CollectionStatus(Guid DocumentId,decimal Total,decimal Collected,decimal Pending,bool Returned,CollectionRow[] Payments,int TotalPayments);

public sealed record ReturnLotInput(Guid DocumentLineId,Guid LotId,decimal Quantity);
public sealed record PartialReturnInput(Guid OperationId,ReturnLotInput[] Lots,decimal RefundAmount,string? RefundMethod,string? RefundReference);
