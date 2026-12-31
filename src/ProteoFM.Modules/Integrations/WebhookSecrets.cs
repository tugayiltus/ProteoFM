using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace ProteoFM.Modules.Integrations;

/// <summary>Keeps the secret that signs the messages of a connection, and signs them.</summary>
public sealed class WebhookSecrets(IDataProtectionProvider protection)
{
    private const string Purpose = "ProteoFM.WebhookSecrets";

    public byte[] Protect(Guid tenantId, Guid connectorId, string address, string secret) =>
        ProtectorOf(tenantId, connectorId, address).Protect(Encoding.UTF8.GetBytes(secret));

    public string Unprotect(Guid tenantId, Guid connectorId, string address, byte[] secret) =>
        Encoding.UTF8.GetString(ProtectorOf(tenantId, connectorId, address).Unprotect(secret));

    /// <summary>
    /// The time stands inside the signature, so a receiver can refuse a message that somebody recorded and sends again.
    /// </summary>
    public static string Sign(string secret, DateTimeOffset at, string payload)
    {
        var time = at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{time}.{payload}"));
        return $"t={time},v1={Convert.ToHexStringLower(hash)}";
    }

    // A secret copied to another connection or address cannot be read there.
    private IDataProtector ProtectorOf(Guid tenantId, Guid connectorId, string address) =>
        protection.CreateProtector(Purpose, tenantId.ToString(), connectorId.ToString(), address);
}
