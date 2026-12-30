using ClickGest.Domain.Common;

namespace ClickGest.Application.Features.Operations;

/// <summary>Command shape validation; business invariants live in Domain and transaction checks at persistence.</summary>
public static class OperationCommandRules
{
    public static bool ValidReceiptDraft(ReceiptInput input)=>input.ReceiptId!=Guid.Empty&&input.Version>=0&&input.Lines is not null&&input.Lines.Length<=100&&CommercialRules.Optional(input.Reference,180);
    public static bool ValidOrderDraft(SaveOrderDraftInput input)=>input.DraftId!=Guid.Empty&&input.Version>=0&&input.Lines is not null&&input.Lines.Length<=100;
    public static bool ValidDelivery(DeliverInput input)=>input.Lines is {Length:>=1 and <=100}&&
        input.Lines.All(x=>x is not null&&CommercialRules.Quantity(x.Quantity))&&input.Lines.Select(x=>x.LineId).Distinct().Count()==input.Lines.Length;
}
