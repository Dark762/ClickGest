using ClickGest.Domain.Common;

namespace ClickGest.Domain.Collections;

public static class CollectionPaymentRules
{
    public static bool ValidMethod(string? method,string? reference)=>
        method is ("CASH" or "CARD" or "TRANSFER" or "OTHER") && CommercialRules.Optional(reference,150);
    public static bool Valid(decimal amount,string? method,string? reference)=>CommercialRules.Amount(amount)&&ValidMethod(method,reference);
}
