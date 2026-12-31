using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace ProteoFM.Modules.Assistance;

/// <summary>What a server outside the installation does for the organization.</summary>
public enum AssistanceService
{
    Transcription,
    Drafting,

    /// <summary>Possible explanations of counted facts. The drafting server gives them (ADR-0085).</summary>
    Explanation,

    /// <summary>Finds the steps in a manual (ADR-0086). It is the server for drafts with its address and its key.</summary>
    ManualSteps,
}

/// <summary>Encrypts the access keys of the servers. Nothing returns one to an administrator.</summary>
public sealed class AssistanceSecrets(IDataProtectionProvider protection)
{
    private const string Purpose = "ProteoFM.AssistanceKeys";

    public byte[] Protect(Guid tenantId, AssistanceService service, string address, string key) =>
        ProtectorOf(tenantId, service, address).Protect(Encoding.UTF8.GetBytes(key));

    public string Unprotect(Guid tenantId, AssistanceService service, string address, byte[] key) =>
        Encoding.UTF8.GetString(ProtectorOf(tenantId, service, address).Unprotect(key));

    // A key copied to another organization, service or address cannot be read there.
    private IDataProtector ProtectorOf(Guid tenantId, AssistanceService service, string address) =>
        protection.CreateProtector(Purpose, tenantId.ToString(), service.ToString(), address);
}
