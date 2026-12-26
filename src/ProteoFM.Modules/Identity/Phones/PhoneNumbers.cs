using System.Globalization;
using System.Text;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Phones;

/// <summary>
/// Brings phone numbers into the one form in which they are stored and compared: E.164, such as +905321234567.
/// A number without its country is refused, because a guess could reach a stranger.
/// </summary>
public static class PhoneNumbers
{
    /// <summary>The same rule for the database.</summary>
    internal const string Pattern = @"^\+[1-9][0-9]{6,14}$";

    internal const int LongestNumber = 16;

    /// <summary>The error of a field whose text is no phone number with its country.</summary>
    internal const string NoNumber = "phone_number";

    private const int FewestDigits = 7;
    private const int MostDigits = 15;
    private const string InternationalPrefix = "00";

    // How people group digits: brackets, dots, slashes and hyphens.
    private const string Separators = "()[].-/";

    private static readonly HashSet<string> ShortCountryCodes =
    [
        "1", "7", "20", "27", "30", "31", "32", "33", "34", "36", "39", "40", "41", "43", "44", "45", "46", "47",
        "48", "49", "51", "52", "53", "54", "55", "56", "57", "58", "60", "61", "62", "63", "64", "65", "66", "81",
        "82", "84", "86", "90", "91", "92", "93", "94", "95", "98",
    ];

    // Italy, Ivory Coast, Benin, Gabon, Congo and San Marino: a zero after the country is a part of the number there.
    // Elsewhere it is only dialled inside the country.
    private static readonly HashSet<string> CountriesThatKeepTheZero = ["39", "225", "229", "241", "242", "378"];

    /// <returns>The number as it is stored, or null when the text is no phone number with a country.</returns>
    public static string? Normalize(string? text)
    {
        if (Compact(text) is not { } compact)
        {
            return null;
        }

        var digits = compact switch
        {
            ['+', .. var rest] => rest,
            _ when compact.StartsWith(InternationalPrefix, StringComparison.Ordinal) =>
                compact[InternationalPrefix.Length..],
            _ => string.Empty,
        };
        if (digits.Length == 0 || digits[0] == '0' || !digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        var country = digits[..Math.Min(CountryLength(digits), digits.Length)];
        var national = digits[country.Length..];
        if (national.StartsWith('0') && !CountriesThatKeepTheZero.Contains(country))
        {
            national = national[1..];
        }

        return country.Length + national.Length is >= FewestDigits and <= MostDigits ? $"+{country}{national}" : null;
    }

    /// <summary>Reads a number that a person has typed, or refuses the field.</summary>
    internal static string Read(string field, string? text)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(text))
        {
            errors[field] = ["required"];
        }

        var phone = Normalize(text);
        if (phone is null)
        {
            errors.TryAdd(field, [NoNumber]);
        }

        RejectedException.ThrowIfAny(errors);
        return phone!;
    }

    private static int CountryLength(string digits) =>
        Enumerable.Range(1, 2).FirstOrDefault(
            length => digits.Length >= length && ShortCountryCodes.Contains(digits[..length]), 3);

    /// <summary>Takes out spaces, separators and invisible characters, which a copied number often has.</summary>
    private static string? Compact(string? text)
    {
        var compact = new StringBuilder();
        foreach (var character in text ?? string.Empty)
        {
            var isSeparator = Separators.Contains(character, StringComparison.Ordinal) || char.IsWhiteSpace(character)
                || char.GetUnicodeCategory(character) is UnicodeCategory.Format or UnicodeCategory.DashPunctuation;
            if (isSeparator)
            {
                continue;
            }

            if (!char.IsAsciiDigit(character) && character != '+')
            {
                return null;
            }

            compact.Append(character);
        }

        return compact.Length == 0 ? null : compact.ToString();
    }
}
