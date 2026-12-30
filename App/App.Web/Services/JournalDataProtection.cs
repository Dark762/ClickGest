using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography.X509Certificates;

namespace App.Web.Services;

/// <summary>Optional explicit, encrypted persistent key ring. Preserve the existing
/// default discriminator/ring when not configured, for local development and upgrades.</summary>
public static class JournalDataProtection
{
    public static IDataProtectionBuilder Configure(IServiceCollection services, IConfiguration configuration)
    {
        var builder = services.AddDataProtection();
        var section = configuration.GetSection("DataProtection");
        var path = section["KeyRingPath"];
        if (string.IsNullOrWhiteSpace(path))
        {
            if (section.GetValue<bool>("RequirePersistentKeyRing"))
                throw new InvalidOperationException("DataProtection:KeyRingPath es obligatorio.");
            return builder;
        }
        if (!Path.IsPathFullyQualified(path))
            throw new InvalidOperationException("DataProtection:KeyRingPath debe ser absoluto.");
        var certificatePath = section["CertificatePath"];
        if (string.IsNullOrWhiteSpace(certificatePath) || !Path.IsPathFullyQualified(certificatePath))
            throw new InvalidOperationException("Configura un certificado PFX para cifrar el anillo de claves.");
        var directory = Directory.CreateDirectory(path);
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(certificatePath, section["CertificatePassword"]);
        if (!certificate.HasPrivateKey || certificate.GetRSAPublicKey() is not { } publicKey)
        {
            certificate.Dispose();
            throw new InvalidOperationException("El certificado debe tener una clave privada RSA.");
        }
        publicKey.Dispose();
        // Keep the existing application discriminator unless the operator explicitly
        // configures one. Changing it or the ring requires draining old journals.
        builder.PersistKeysToFileSystem(directory).ProtectKeysWithCertificate(certificate);
        if (!string.IsNullOrWhiteSpace(section["ApplicationName"]))
            builder.SetApplicationName(section["ApplicationName"]!);
        return builder;
    }
}
