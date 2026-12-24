using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>Encrypts the secrets of providers. Nothing returns them to an administrator.</summary>
public sealed class ProviderSecrets(IDataProtectionProvider protection)
{
    private const string Purpose = "ProteoFM.ProviderSecrets";

    public byte[] Protect(Guid tenantId, Guid providerId, string secret) =>
        ProtectorOf(tenantId, providerId).Protect(Encoding.UTF8.GetBytes(secret));

    public string Unprotect(Guid tenantId, Guid providerId, byte[] secret) =>
        Encoding.UTF8.GetString(ProtectorOf(tenantId, providerId).Unprotect(secret));

    // A value copied to another provider or organization cannot be read there.
    private IDataProtector ProtectorOf(Guid tenantId, Guid providerId) =>
        protection.CreateProtector(Purpose, tenantId.ToString(), providerId.ToString());
}
