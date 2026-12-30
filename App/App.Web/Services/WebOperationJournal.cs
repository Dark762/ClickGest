using System.Text.Json;
using App.Shared.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.JSInterop;

namespace App.Web.Services;

/// <summary>IndexedDB contains only authenticated ciphertext and an opaque operation identifier.
/// The protector purpose includes user and tenant; modules share the journal. No browser-side decryption key.</summary>
public sealed class WebOperationJournal(IDataProtectionProvider provider,IJSRuntime js):IOperationJournal
{
    private IDataProtector Protector(string scope)=>provider.CreateProtector("ClickGest.OperationJournal.v1",scope);
    public async Task<JournalEntry?> ReadAsync(string scope)
    {
        var meta=await js.InvokeAsync<StoredMetadata?>("cgOperationJournal.read",scope);
        if(meta is null)return null;
        if(meta.Length is <1 or >512*1024)throw new InvalidOperationException("Registro local demasiado grande.");
        // Read in bounded chunks below the SignalR inbound message limit.
        var encrypted=new System.Text.StringBuilder(meta.Length);
        for(var offset=0;offset<meta.Length;offset+=8192)
        {
            var chunk=await js.InvokeAsync<string?>("cgOperationJournal.readChunk",scope,meta.Id,offset);
            if(chunk is null||chunk.Length!=Math.Min(8192,meta.Length-offset))
                throw new InvalidOperationException("El registro local cambió durante la lectura.");
            encrypted.Append(chunk);
        }
        var entry=JsonSerializer.Deserialize<JournalEntry>(Protector(scope).Unprotect(encrypted.ToString()),JournalEntry.JsonOptions)
            ??throw new InvalidOperationException("Operación local ilegible.");
        if(entry.OperationId.ToString("D")!=meta.Id)throw new InvalidOperationException("Identificador local incompatible.");
        return entry;
    }
    public sealed record StoredMetadata(string Id,int Length);
    public Task<bool> TryAddAsync(string scope,JournalEntry entry)=>
        js.InvokeAsync<bool>("cgOperationJournal.add",scope,entry.OperationId.ToString("D"),
            Protector(scope).Protect(JsonSerializer.Serialize(entry,JournalEntry.JsonOptions))).AsTask();
    public Task RemoveAsync(string scope,Guid operationId)=>
        js.InvokeVoidAsync("cgOperationJournal.remove",scope,operationId.ToString("D")).AsTask();
}
