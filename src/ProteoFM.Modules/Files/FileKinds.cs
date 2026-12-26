namespace ProteoFM.Modules.Files;

/// <summary>
/// The kinds of files that the storage takes. This is the only list of them: an upload is held against it, and a procedure
/// can only be published when it asks for nothing else and holds nothing else.
/// </summary>
public static class FileKinds
{
    internal const string Pdf = "application/pdf";
    internal const string Mp3 = "audio/mpeg";
    internal const string Mp4 = "audio/mp4";
    internal const string Ogg = "audio/ogg";
    internal const string Wav = "audio/wav";
    internal const string Video = "video/mp4";

    private const string SoundPrefix = "audio/";
    private const string OggContainer = "application/ogg";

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
        [Video] = [".mp4"],
    };

    /// <summary>What a field of a procedure can be answered with. A video explains work and is no evidence of it.</summary>
    public static IReadOnlyCollection<string> Storable { get; } = [.. Endings.Keys.Where(type => type != Video)];

    /// <summary>The kinds that the image service makes a preview of.</summary>
    internal static string[] Images { get; } =
        [.. Endings.Keys.Where(type => type.StartsWith("image/", StringComparison.Ordinal))];

    /// <summary>
    /// Whether the sender may mean a sound. Some name only the container of an Ogg file. The content decides about the kind.
    /// </summary>
    internal static bool MayBeSound(string claimed) =>
        claimed.StartsWith(SoundPrefix, StringComparison.OrdinalIgnoreCase)
        || claimed.Split(';')[0].Trim().Equals(OggContainer, StringComparison.OrdinalIgnoreCase);

    internal static bool IsImage(string contentType) => Images.Contains(contentType);

    internal static bool IsSound(string contentType) => contentType.StartsWith(SoundPrefix, StringComparison.Ordinal);

    internal static string AddEnding(string name, string contentType)
    {
        var endings = Endings[contentType];
        return endings.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) ? name : name + endings[0];
    }
}
