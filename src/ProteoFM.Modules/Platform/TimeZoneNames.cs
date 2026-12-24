using System.Text.RegularExpressions;

namespace ProteoFM.Modules.Platform;

public static partial class TimeZoneNames
{
    /// <summary>
    /// The lookup turns the name into a file path, so its form is checked first. Browsers know IANA names only.
    /// </summary>
    public static bool IsSupported(string name) =>
        Form().IsMatch(name) && TimeZoneInfo.TryFindSystemTimeZoneById(name, out var zone) && zone.HasIanaId;

    [GeneratedRegex(@"\A(?=.{1,64}\z)[A-Za-z0-9_+-]+(/[A-Za-z0-9_+-]+){0,2}\z")]
    private static partial Regex Form();
}
