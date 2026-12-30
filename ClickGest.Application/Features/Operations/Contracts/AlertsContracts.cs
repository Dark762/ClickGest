namespace ClickGest.Application.Features.Operations;

public sealed record AlertPreferences(int ExpiryDays,bool EmailEnabled);
public sealed record SaveAlertPreferences(Guid OperationId,int ExpiryDays,bool EmailEnabled);
public sealed record InventoryAlert(Guid SubjectId,string Kind,string ProductName,DateTime? Expiry,DateTime LastSeen);
