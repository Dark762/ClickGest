namespace ClickGest.Application.Features.Operations;

public sealed record DocumentCollectionSummary(Guid DocumentId,decimal Collected,decimal Pending,bool Returned);

public sealed record CollectionInput(Guid OperationId,decimal Amount,string Method,string? Reference);

public sealed record CollectionRow(Guid Id,decimal Amount,string Method,string? Reference,DateTime CollectedAt);

public sealed record CollectionStatus(Guid DocumentId,decimal Total,decimal Collected,decimal Pending,bool Returned,CollectionRow[] Payments,int TotalPayments);
