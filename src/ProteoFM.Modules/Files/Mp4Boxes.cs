using System.Buffers.Binary;

namespace ProteoFM.Modules.Files;

/// <summary>What the tracks of an MP4 file hold.</summary>
[Flags]
internal enum Mp4Tracks
{
    /// <summary>The file is broken, has no track, or one of its tracks is neither sound nor pictures.</summary>
    None = 0,
    Sound = 1,
    Pictures = 2,
}

/// <summary>Follows the parts of an MP4 file, which is a tree of boxes. Decodes nothing.</summary>
internal static class Mp4Boxes
{
    private const int Head = 8;
    private const int LongHead = 16;
    private const int BrandEnd = 12;
    private const int HandlerType = 8;

    public static bool IsContainer(ReadOnlySpan<byte> file) => file.Length > Head && file[4..].StartsWith("ftyp"u8);

    /// <summary>The container of QuickTime is built the same way, but it is another kind of file.</summary>
    public static bool IsQuickTime(ReadOnlySpan<byte> file) =>
        file.Length >= BrandEnd && file[Head..].StartsWith("qt  "u8);

    /// <summary>Every track names its kind. One track of another kind is enough to refuse the file.</summary>
    public static Mp4Tracks ReadTracks(ReadOnlySpan<byte> file)
    {
        var tracks = Mp4Tracks.None;
        while (!file.IsEmpty)
        {
            if (!TryTakeBox(ref file, out var name, out var content)
                || (name.SequenceEqual("moov"u8) && !TryReadMovie(content, ref tracks)))
            {
                return Mp4Tracks.None;
            }
        }

        return tracks;
    }

    private static bool TryReadMovie(ReadOnlySpan<byte> movie, ref Mp4Tracks tracks)
    {
        while (!movie.IsEmpty)
        {
            if (!TryTakeBox(ref movie, out var name, out var track))
            {
                return false;
            }

            if (name.SequenceEqual("trak"u8))
            {
                var kind = ReadTrack(track);
                if (kind == Mp4Tracks.None)
                {
                    return false;
                }

                tracks |= kind;
            }
        }

        return true;
    }

    private static Mp4Tracks ReadTrack(ReadOnlySpan<byte> track) =>
        !TryFind(track, "mdia"u8, out var media) || !TryFind(media, "hdlr"u8, out var handler) || handler.Length < HandlerType
            ? Mp4Tracks.None
            : handler[HandlerType..].StartsWith("soun"u8) ? Mp4Tracks.Sound
            : handler[HandlerType..].StartsWith("vide"u8) ? Mp4Tracks.Pictures
            : Mp4Tracks.None;

    private static bool TryFind(ReadOnlySpan<byte> boxes, ReadOnlySpan<byte> wanted, out ReadOnlySpan<byte> found)
    {
        while (TryTakeBox(ref boxes, out var name, out found))
        {
            if (name.SequenceEqual(wanted))
            {
                return true;
            }
        }

        found = default;
        return false;
    }

    /// <summary>A box is its length, a name and the content. Length 1 stands for a longer number, 0 for the rest of the file.</summary>
    private static bool TryTakeBox(
        scoped ref ReadOnlySpan<byte> rest, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> content)
    {
        name = default;
        content = default;
        if (rest.Length < Head)
        {
            return false;
        }

        ulong length = BinaryPrimitives.ReadUInt32BigEndian(rest);
        var head = length == 1 ? LongHead : Head;
        if (rest.Length < head)
        {
            return false;
        }

        length = length switch
        {
            0 => (ulong)rest.Length,
            1 => BinaryPrimitives.ReadUInt64BigEndian(rest[Head..]),
            _ => length,
        };
        if (length < (ulong)head || length > (ulong)rest.Length)
        {
            return false;
        }

        name = rest[4..Head];
        content = rest[head..(int)length];
        rest = rest[(int)length..];
        return true;
    }
}
