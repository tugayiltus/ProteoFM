using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity.Phones;

/// <summary>
/// One request for a code by text message. It also counts for the limits, so it stays for a day after its use. An
/// attempt that got no message because of the limit of somebody else is a row without a number.
/// </summary>
public sealed class PhoneCode : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    public const int MostTries = 5;

    private const int SubjectSize = 16;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Who confirms the number: a person, or the address of a guest as <see cref="SubjectOf"/> writes it.</summary>
    public required Guid SubjectId { get; init; }

    /// <summary>The proof that a guest had at the request. The code works with this one only. Null for a person.</summary>
    public Guid? ProofId { get; init; }

    /// <summary>The link through which a guest came. Null for a person in the own profile.</summary>
    public Guid? JoinLinkId { get; init; }

    /// <summary>Null when no message went out, and after the number was cleared. The row then only counts.</summary>
    public string? Phone { get; init; }

    /// <summary>The code itself stands in the message only. Null until the message is written, and after the use.</summary>
    public byte[]? CodeHash { get; set; }

    /// <summary>The encrypted key of the hash. Without it, a copy of the database would give away so short a code.</summary>
    public byte[]? CodeKey { get; set; }

    public int Tries { get; set; }

    public DateTimeOffset? UsedAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>
    /// Stands for the address of a guest in one organization. Each new proof of an address gives the same value, so
    /// the limits go on, and the address cannot be read from it.
    /// </summary>
    internal static Guid SubjectOf(Guid tenantId, string normalizedEmail)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId}:{normalizedEmail}"));
        return new Guid(hash.AsSpan(0, SubjectSize));
    }
}

/// <summary>Creates and compares the six digits of a code. The keys of the installation stand outside of the database.</summary>
public sealed class PhoneCodeSecrets(IDataProtectionProvider protection)
{
    private const string Purpose = "ProteoFM.PhoneCodes";
    private const int CodeCount = 1_000_000;
    private const int KeySize = 32;

    /// <summary>Gives the row a new code.</summary>
    /// <returns>The code for the message.</returns>
    internal string Renew(PhoneCode row)
    {
        var code = RandomNumberGenerator.GetInt32(CodeCount).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        var key = RandomNumberGenerator.GetBytes(KeySize);
        row.CodeHash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(code));
        row.CodeKey = ProtectorOf(row).Protect(key);
        return code;
    }

    internal bool Matches(PhoneCode row, string? code) =>
        row is { CodeHash: { } hash, CodeKey: { } key }
        && CryptographicOperations.FixedTimeEquals(
            HMACSHA256.HashData(ProtectorOf(row).Unprotect(key), Encoding.UTF8.GetBytes(code?.Trim() ?? string.Empty)),
            hash);

    // The row is part of the purpose, so a key copied to another row cannot be read there.
    private IDataProtector ProtectorOf(PhoneCode row) => protection.CreateProtector(Purpose, row.Id.ToString());
}
