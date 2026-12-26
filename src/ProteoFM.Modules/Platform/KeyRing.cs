using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.XmlEncryption;
using Microsoft.Extensions.Logging.Abstractions;

namespace ProteoFM.Modules.Platform;

/// <summary>
/// The files with the shared keys. Whoever reads a key can make cookies and links and open stored secrets, so the
/// files are encrypted with a certificate that is kept apart from them.
/// </summary>
internal static class KeyRing
{
    public const string CertificateSetting = "DataProtection:CertificateFile";
    private const string Certificates = "http://www.w3.org/2000/09/xmldsig#";
    private const string Keys = "http://schemas.asp.net/2015/03/dataProtection";

    public static X509Certificate2 ReadCertificate(string path)
    {
        try
        {
            var certificate = X509Certificate2.CreateFromPemFile(path);
            using var key = certificate.GetRSAPrivateKey();
            return key is null ? throw new CryptographicException("The key is not an RSA key.") : certificate;
        }
        catch (Exception error) when (error is CryptographicException or IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"{CertificateSetting} must name a PEM file with an RSA certificate and its private key.", error);
        }
    }

    /// <summary>
    /// Encrypts the keys of an installation that kept them readable. They stay the same keys, so nobody is signed
    /// out and no link breaks. Several processes can do this at once: each one replaces a file as a whole.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A key belongs to another certificate. Without this check the process would quietly start with new keys.
    /// </exception>
    public static void Encrypt(DirectoryInfo directory, X509Certificate2 certificate)
    {
        if (!directory.Exists)
        {
            return;
        }

        var encryptor = new CertificateXmlEncryptor(certificate, NullLoggerFactory.Instance);
        var own = Convert.ToBase64String(certificate.RawData);
        foreach (var file in directory.GetFiles("key-*.xml"))
        {
            var document = XDocument.Load(file.FullName);
            if (document.Descendants(XName.Get("X509Certificate", Certificates))
                .Any(stored => string.Concat(stored.Value.Where(letter => !char.IsWhiteSpace(letter))) != own))
            {
                throw new InvalidOperationException(
                    $"The keys in DataProtection:KeysPath belong to another certificate than {CertificateSetting}. "
                    + "Restore the certificate that was used before.");
            }

            var readable = document.Descendants()
                .Where(element => (bool?)element.Attribute(XName.Get("requiresEncryption", Keys)) == true).ToList();
            if (readable.Count == 0)
            {
                continue;
            }

            foreach (var element in readable)
            {
                var encrypted = encryptor.Encrypt(new XElement(element));
                element.ReplaceWith(new XElement(
                    XName.Get("encryptedSecret", Keys),
                    new XAttribute("decryptorType", encrypted.DecryptorType.AssemblyQualifiedName!),
                    encrypted.EncryptedElement));
            }

            Replace(file, document);
        }
    }

    // The new file has another ending until it is complete, so nobody takes it for a key.
    private static void Replace(FileInfo file, XDocument document)
    {
        var complete = $"{file.FullName}.{Guid.NewGuid():N}.new";
        document.Save(complete);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(complete, file.UnixFileMode);
        }

        File.Move(complete, file.FullName, overwrite: true);
    }
}
