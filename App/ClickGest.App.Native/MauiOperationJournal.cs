using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using global::App.Shared.Services;
using Microsoft.Maui.Storage;

namespace ClickGest.App.Native;

/// <summary>Encrypted journal in app-private storage; only the AES key is kept in
/// native SecureStorage. A lost key or write error blocks the operation.</summary>
public sealed class MauiOperationJournal:IOperationJournal
{
    private static readonly SemaphoreSlim Gate=new(1,1);
    private const string KeyName="clickgest.operation-journal.key.v1";
    private static string FilePath(string scope)=>Path.Combine(FileSystem.AppDataDirectory,
        "operation-"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope)))+".bin");
    private static async Task<byte[]> Key(bool create)
    {
        var existing=await SecureStorage.Default.GetAsync(KeyName);
        if(existing is not null)return Convert.FromBase64String(existing);
        if(!create)throw new CryptographicException("Clave local no disponible.");
        var key=RandomNumberGenerator.GetBytes(32);
        await SecureStorage.Default.SetAsync(KeyName,Convert.ToBase64String(key));
        return key;
    }
    private static async Task<JournalEntry?> ReadCore(string scope)
    {
        var path=FilePath(scope);
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length is <28 or >512*1024)throw new InvalidOperationException("Registro local no válido.");
        var blob=await File.ReadAllBytesAsync(path);
        var key=await Key(false);
        var plain=new byte[blob.Length-28];
        try
        {
            using var aes=new AesGcm(key,16);
            aes.Decrypt(blob.AsSpan(0,12),blob.AsSpan(28),blob.AsSpan(12,16),plain,Encoding.UTF8.GetBytes(scope));
            return JsonSerializer.Deserialize<JournalEntry>(plain,JournalEntry.JsonOptions)
                ??throw new InvalidOperationException("Operación local ilegible.");
        }
        finally{CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(plain);}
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
            var key=await Key(true);
            var plain=JsonSerializer.SerializeToUtf8Bytes(entry,JournalEntry.JsonOptions);
            var blob=new byte[28+plain.Length];
            RandomNumberGenerator.Fill(blob.AsSpan(0,12));
            var path=FilePath(scope);var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using(var aes=new AesGcm(key,16))
                    aes.Encrypt(blob.AsSpan(0,12),plain,blob.AsSpan(28),blob.AsSpan(12,16),Encoding.UTF8.GetBytes(scope));
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {await file.WriteAsync(blob);file.Flush(true);}
                File.Move(temp,path,false);
                return true;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);CryptographicOperations.ZeroMemory(plain);
                if(File.Exists(temp))File.Delete(temp);
            }
        }
        finally{Gate.Release();}
    }
    public async Task RemoveAsync(string scope,Guid operationId)
    {
        await Gate.WaitAsync();
        try{if((await ReadCore(scope))?.OperationId==operationId)File.Delete(FilePath(scope));}
        finally{Gate.Release();}
    }
}
