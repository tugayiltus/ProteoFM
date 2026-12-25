using System.Security.Cryptography;
using System.Text;

namespace ProteoFM.Modules.Identity.Invitations;

/// <summary>Creates the secret of an invitation link. Only its hash is stored.</summary>
internal static class InvitationCode
{
    private const int Size = 32;

    public static string Create() => Convert.ToHexString(RandomNumberGenerator.GetBytes(Size));

    public static byte[] Hash(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(code));
}
