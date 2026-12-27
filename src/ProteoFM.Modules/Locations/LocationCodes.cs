using System.Globalization;

namespace ProteoFM.Modules.Locations;

/// <summary>Finds the codes for the places below a copied location.</summary>
public static class LocationCodes
{
    private const char Separator = '-';

    /// <summary>
    /// The code of the copied top takes the place of the code of the source at the start of the code, or stands before
    /// it. A number at the end makes a code free that is in use, and what does not fit is cut off before the number.
    /// </summary>
    /// <param name="code">The code of the place that is copied.</param>
    /// <param name="source">The code of the location that is copied with everything below it.</param>
    /// <param name="copy">The code that the person chose for the copy of that location.</param>
    /// <param name="longest">The longest code that can be stored.</param>
    /// <param name="taken">The codes that are in use. The new one is added.</param>
    public static string ForCopy(string code, string source, string copy, int longest, ISet<string> taken)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(taken);
        var isPrefixed = code.Length > source.Length && code.StartsWith(source, StringComparison.Ordinal)
            && !char.IsLetterOrDigit(code[source.Length]);
        var wanted = isPrefixed ? copy + code[source.Length..] : $"{copy}{Separator}{code}";
        var found = Cut(wanted, longest);
        for (var number = 2; !taken.Add(found); number++)
        {
            var ending = string.Create(CultureInfo.InvariantCulture, $"{Separator}{number}");
            found = Cut(wanted, longest - ending.Length) + ending;
        }

        return found;
    }

    /// <summary>Cuts no character of two parts in half, because the database refuses the rest of it.</summary>
    private static string Cut(string text, int longest)
    {
        if (text.Length <= longest)
        {
            return text;
        }

        var end = char.IsHighSurrogate(text[longest - 1]) ? longest - 1 : longest;
        return text[..end].TrimEnd();
    }
}
