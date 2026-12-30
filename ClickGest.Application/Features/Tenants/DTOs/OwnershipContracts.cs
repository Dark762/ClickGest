namespace ClickGest.Application.Features.Administration;

public sealed record OwnershipRequest(Guid UserId, string Password);

public sealed record OwnershipAcceptance(string Token, string Password);

public sealed record OwnershipDelivery(Guid Id, string Email, string Token);

public sealed record OwnershipPending(Guid Id, string OwnerName, string RecipientName, DateTime ExpiresAt, bool CanAccept, bool CanCancel);
