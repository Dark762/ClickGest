using System.Text.Json;
using App.Shared.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.JSInterop;

namespace App.Web.Services;

/// <summary>IndexedDB contains only authenticated ciphertext and an opaque operation identifier.
/// The protector purpose includes user, tenant and module; no browser-side decryption key.</summary>
public sealed class WebOperationJournal(IDataProtectionProvider provider,IJSRuntime js):IOperationJournal
{
    private IDataProtector Protector(string scope)=>provider.CreateProtector("ClickGest.OperationJournal.v1",scope);
    public async Task<JournalEntry?> ReadAsync(string scope)
    {
        var encrypted=await js.InvokeAsync<string?>("cgOperationJournal.read",scope);
        return encrypted is null?null:JsonSerializer.Deserialize<JournalEntry>(Protector(scope).Unprotect(encrypted),JournalEntry.JsonOptions)
            ??throw new InvalidOperationException("Operación local ilegible.");
    }
    public Task<bool> TryAddAsync(string scope,JournalEntry entry)=>
        js.InvokeAsync<bool>("cgOperationJournal.add",scope,entry.OperationId.ToString("D"),
            Protector(scope).Protect(JsonSerializer.Serialize(entry,JournalEntry.JsonOptions))).AsTask();
    public Task RemoveAsync(string scope,Guid operationId)=>
        js.InvokeVoidAsync("cgOperationJournal.remove",scope,operationId.ToString("D")).AsTask();
}
