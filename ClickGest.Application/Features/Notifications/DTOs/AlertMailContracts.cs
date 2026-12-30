namespace ClickGest.Application.Features.Operations;

public sealed record AlertMailClaim(Guid Id,Guid ClaimId);

public sealed record AlertMailRecipient(string Email,string CompanyName);
