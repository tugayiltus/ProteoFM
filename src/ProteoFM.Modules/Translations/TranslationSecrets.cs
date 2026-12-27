using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace ProteoFM.Modules.Translations;

/// <summary>Encrypts the access key of a translation server. Nothing returns it to an administrator.</summary>
public sealed class TranslationSecrets(IDataProtectionProvider protection)
{
    private const string Purpose = "ProteoFM.TranslationKeys";

    public byte[] Protect(Guid tenantId, string address, string key) =>
        ProtectorOf(tenantId, address).Protect(Encoding.UTF8.GetBytes(key));

    public string Unprotect(Guid tenantId, string address, byte[] key) =>
        Encoding.UTF8.GetString(ProtectorOf(tenantId, address).Unprotect(key));

    // A key copied to another organization or address cannot be read there.
    private IDataProtector ProtectorOf(Guid tenantId, string address) =>
        protection.CreateProtector(Purpose, tenantId.ToString(), address);
}
