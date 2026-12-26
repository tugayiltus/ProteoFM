using System.Security.Cryptography;
using System.Text;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders.Guests;

/// <summary>
/// What a guest follows a request with. It comes from the secret of the link and from a random key that the browser of the
/// guest made, so a repeat gives the same one although only its hash is stored.
/// </summary>
/// <param name="Value">The key as the guest gets it.</param>
/// <param name="GuestId">Stands for the guest in the request and in its photos. The key cannot be read from it.</param>
internal sealed record GuestKey(string Value, Guid GuestId)
{
    /// <summary>32 random bytes, written as hexadecimal digits.</summary>
    private const int SendKeyLength = 64;
    private const int GuestIdBytes = 16;

    public byte[] Hash => HashOf(Value);

    public static byte[] HashOf(string value) => LinkCode.Hash(value);

    /// <exception cref="RejectedException">The key of the browser is not one.</exception>
    public static GuestKey Create(string? code, string? sendKey)
    {
        if (sendKey is not { Length: SendKeyLength } || !sendKey.All(char.IsAsciiHexDigit))
        {
            throw FieldChecks.NotSupported("sendKey");
        }

        var value = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(code ?? string.Empty), Encoding.UTF8.GetBytes(sendKey)));
        var person = SHA256.HashData(Encoding.UTF8.GetBytes($"guest:{value}"));
        return new GuestKey(value, new Guid(person.AsSpan(0, GuestIdBytes)));
    }
}
