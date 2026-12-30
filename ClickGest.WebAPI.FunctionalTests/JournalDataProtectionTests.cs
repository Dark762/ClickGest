using App.Web.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Xunit;

namespace ClickGest.WebAPI.FunctionalTests;

public sealed class JournalDataProtectionTests
{
    [Fact]
    public void Configured_ring_recovers_ciphertext_after_provider_restart()
    {
        var root = Directory.CreateTempSubdirectory("cg-keys-");
        try
        {
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=ClickGest Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            var pfx = Path.Combine(root.FullName,"test.pfx");
            File.WriteAllBytes(pfx,certificate.Export(X509ContentType.Pfx,"test-only"));
            var ring = Path.Combine(root.FullName,"ring");
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["DataProtection:KeyRingPath"]=ring,
                ["DataProtection:CertificatePath"]=pfx,
                ["DataProtection:CertificatePassword"]="test-only",
                ["DataProtection:ApplicationName"]="ClickGest.Test",
                ["DataProtection:RequirePersistentKeyRing"]="true"
            }).Build();
            ServiceProvider Start()
            {
                var services = new ServiceCollection();
                services.AddLogging();
                JournalDataProtection.Configure(services,config);
                return services.BuildServiceProvider();
            }
            string ciphertext;
            using (var first = Start())
                ciphertext=first.GetRequiredService<IDataProtectionProvider>().CreateProtector("ClickGest.OperationJournal.v1","user1/tenant1").Protect("operación");
            Assert.Contains(Directory.GetFiles(ring,"*.xml"), file => File.ReadAllText(file).Contains("encryptedSecret"));
            using var second = Start();
            var provider=second.GetRequiredService<IDataProtectionProvider>();
            Assert.Equal("operación",provider.CreateProtector("ClickGest.OperationJournal.v1","user1/tenant1").Unprotect(ciphertext));
            Assert.Throws<CryptographicException>(()=>provider.CreateProtector("ClickGest.OperationJournal.v1","user1/tenant2").Unprotect(ciphertext));
        }
        finally {root.Delete(true);}
    }
    [Fact]
    public void Required_ring_fails_closed_without_config()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        { ["DataProtection:RequirePersistentKeyRing"]="true" }).Build();
        Assert.Throws<InvalidOperationException>(()=>JournalDataProtection.Configure(new ServiceCollection(),cfg));
    }
}
