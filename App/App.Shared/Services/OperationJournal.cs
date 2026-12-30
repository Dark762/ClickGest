using System.Text.Json;

namespace App.Shared.Services;

/// <summary>A single unresolved write per authenticated user, tenant and module.
/// Storage implementations must insert without replacing an earlier operation.</summary>
public interface IOperationJournal
{
    Task<JournalEntry?> ReadAsync(string scope);
    Task<bool> TryAddAsync(string scope, JournalEntry entry);
    Task RemoveAsync(string scope, Guid operationId);
}

public sealed record JournalEntry(Guid OperationId,string Path,JsonElement Payload,string Message)
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    public static string Scope(Guid user,Guid tenant,string area)
    {
        if(user==Guid.Empty||tenant==Guid.Empty||area is not ("inventory" or "orders" or "documents"))
            throw new ArgumentException("Contexto de operación no válido.");
        return $"cg.operation.v1.{user:N}.{tenant:N}";
    }
    public static JournalEntry Create(string area,string path,object payload,string message)
    {
        var json=JsonSerializer.SerializeToElement(payload,JsonOptions);
        if(!json.TryGetProperty("operationId",out var id)||!id.TryGetGuid(out var operationId)||operationId==Guid.Empty)
            throw new ArgumentException("Identificador de operación no válido.");
        var entry=new JournalEntry(operationId,path,json,message);
        entry.Validate(area);
        return entry;
    }
    public void Validate(string area)
    {
        var parts=Path.Split('/');
        // Routes are explicitly allowlisted; a recovered operation can be reviewed from another module.
        area=parts[0] switch {"inventory"=>"inventory","orders" or "order-drafts"=>"orders","documents"=>"documents",_=>""};
        bool match=area switch
        {
            "inventory" => Path is "inventory/settings" or "inventory/alert-preferences" or "inventory/adjustments" or "inventory/lots/state" or "inventory/receipts" or "inventory/receipt-documents/save" or "inventory/receipt-documents/confirm"
                || (parts.Length==4&&parts[0]=="inventory"&&parts[1]=="receipt-documents"&&Guid.TryParseExact(parts[2],"D",out _)&&parts[3]=="delete"),
            "orders" => Path is "orders" or "order-drafts/save"
                || (parts.Length==3&&Guid.TryParseExact(parts[1],"D",out _)&&
                    ((parts[0]=="orders"&&parts[2] is "prepare" or "cancel" or "deliver")||
                     (parts[0]=="order-drafts"&&parts[2] is "delete" or "confirm" or "direct-sale"))),
            "documents" => parts.Length==3&&parts[0]=="documents"&&Guid.TryParseExact(parts[1],"D",out _)&&parts[2] is "return" or "collections" or "partial-return",
            _=>false
        };
        if(!match||OperationId==Guid.Empty||Payload.ValueKind!=JsonValueKind.Object||
            !Payload.TryGetProperty("operationId",out var id)||!id.TryGetGuid(out var actual)||actual!=OperationId||
            System.Text.Encoding.UTF8.GetByteCount(Payload.GetRawText())>128*1024||Message.Length>500)
            throw new InvalidOperationException("Operación local no válida.");
    }
}
