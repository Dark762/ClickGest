namespace ClickGest.Application.Features.Operations;

public sealed record OperationResult(Guid? Id,string? Error,int Status=200);
