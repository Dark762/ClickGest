using System.Text.Json;
using App.Shared.Services;
using Microsoft.Maui.Storage;

namespace App.Mobile;

/// <summary>Native platform protected storage, isolated by user/tenant/module.
/// An unavailable secure store blocks the write instead of falling back to plaintext.</summary>
public sealed class MauiOperationJournal:IOperationJournal
{
    private static readonly SemaphoreSlim Gate=new(1,1);
    private static async Task<JournalEntry?> ReadCore(string scope)
    {
        var value=await SecureStorage.Default.GetAsync(scope);
        return value is null?null:JsonSerializer.Deserialize<JournalEntry>(value,JournalEntry.JsonOptions)
            ??throw new InvalidOperationException("Operación local ilegible.");
    }
    public async Task<JournalEntry?> ReadAsync(string scope)
    {
        await Gate.WaitAsync();
        try{return await ReadCore(scope);}finally{Gate.Release();}
    }
    public async Task<bool> TryAddAsync(string scope,JournalEntry entry)
    {
        await Gate.WaitAsync();
        try
        {
            var old=await ReadCore(scope);
            if(old is not null)return old.OperationId==entry.OperationId;
            await SecureStorage.Default.SetAsync(scope,JsonSerializer.Serialize(entry,JournalEntry.JsonOptions));
            return true;
        }
        finally{Gate.Release();}
    }
    public async Task RemoveAsync(string scope,Guid operationId)
    {
        await Gate.WaitAsync();
        try{if((await ReadCore(scope))?.OperationId==operationId)SecureStorage.Default.Remove(scope);}
        finally{Gate.Release();}
    }
}
