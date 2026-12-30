namespace ClickGest.Application.Features.Operations;

public sealed record OperationOption(Guid Id,string Name);

public sealed record OperationProduct(Guid Id,string Name,string UnitCode,decimal Price,decimal? TaxRate,bool RequiresLot=false,bool RequiresExpiry=false,string? Sku=null,decimal OnHand=0,decimal Reserved=0,decimal Available=0);

public sealed record OperationPresentation(Guid Id,Guid ProductId,string Name,decimal Factor,decimal Price);

public sealed record OperationOptions(OperationProduct[] Products,OperationPresentation[] Presentations,OperationOption[] Parties,bool HasMoreProducts=false);

public sealed record PagedRows<T>(T[] Rows,int Total);
