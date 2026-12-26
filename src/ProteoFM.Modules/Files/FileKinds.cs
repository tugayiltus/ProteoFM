namespace ProteoFM.Modules.Files;

/// <summary>
/// The kinds of files that the storage takes. This is the only list of them: an upload is held against it, and a procedure
/// can only be published when it asks for nothing else.
/// </summary>
public static class FileKinds
{
    internal const string Pdf = "application/pdf";
    internal const string SoundPrefix = "audio/";
    internal const string Mp3 = "audio/mpeg";
    internal const string Mp4 = "audio/mp4";
    internal const string Ogg = "audio/ogg";
    internal const string Wav = "audio/wav";

    // The first ending is added to a name that has none of them. A file never gets the ending of another type.
    private static readonly Dictionary<string, string[]> Endings = new()
    {
        ["image/jpeg"] = [".jpg", ".jpeg"],
        ["image/png"] = [".png"],
        ["image/webp"] = [".webp"],
        [Pdf] = [".pdf"],
        [Mp3] = [".mp3"],
        [Mp4] = [".m4a", ".mp4"],
        [Ogg] = [".ogg", ".oga", ".opus"],
        [Wav] = [".wav"],
    };

    public static IReadOnlyCollection<string> Storable => Endings.Keys;

    /// <summary>The kinds that the image service makes a preview of.</summary>
    internal static string[] Images { get; } =
        [.. Endings.Keys.Where(type => type.StartsWith("image/", StringComparison.Ordinal))];

    internal static bool IsImage(string contentType) => Images.Contains(contentType);

    internal static string AddEnding(string name, string contentType)
    {
        var endings = Endings[contentType];
        return endings.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) ? name : name + endings[0];
    }
}
