namespace ProteoFM.Modules.Files;

/// <summary>
/// Finds out from its content whether a file is a video that a browser can show. It follows the parts of the file and
/// decodes nothing. Only MP4 is taken, with at least one track of pictures and besides them only sound. How the pictures
/// are encoded is not looked at (ADR-0040).
/// </summary>
public static class VideoKind
{
    /// <summary>Returns the kind in <see cref="FileKinds"/>, or nothing.</summary>
    public static string? Read(ReadOnlySpan<byte> video) =>
        Mp4Boxes.IsContainer(video) && !Mp4Boxes.IsQuickTime(video)
            && (Mp4Boxes.ReadTracks(video) & Mp4Tracks.Pictures) != 0
            ? FileKinds.Video
            : null;
}
