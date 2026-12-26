using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>The certificate that protects the shared keys, in one file as an installation has it.</summary>
public sealed class KeyCertificate : IDisposable
{
    private const int KeySize = 3072;

    public KeyCertificate()
    {
        using var key = RSA.Create(KeySize);
        var now = DateTimeOffset.UtcNow;
        using var certificate = new CertificateRequest(
                "CN=proteofm-keys", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        File.WriteAllText(Path, $"{key.ExportPkcs8PrivateKeyPem()}\n{certificate.ExportCertificatePem()}\n");
    }

    public string Path { get; } = System.IO.Path.GetTempFileName();

    public KeyValuePair<string, string?> Setting => new("DataProtection:CertificateFile", Path);

    public void Dispose() => File.Delete(Path);
}
