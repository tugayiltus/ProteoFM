using System.Buffers.Binary;
using System.Text;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Finds out from its content what kind of sound a file is. It follows the parts of the file and decodes nothing. A
/// container with a track, a stream or a part that is not known to belong to a sound is refused. What stands inside the sound
/// itself, in a tag or in a box without a track is not looked at (ADR-0036).
/// </summary>
public static class SoundKind
{
    private const int Mp3TagHead = 10;
    private const int Mp3TagFooter = 10;
    private const byte Mp3HasFooter = 0x10;
    private const int Mp3FrameHead = 4;

    private const int Mp3OldTag = 128;
    private const int Mp3ApeTag = 32;
    private const int Mp3ApeSize = 12;
    private const int Mp3ApeFlags = 20;
    private const uint Mp3ApeHasHead = 0x8000_0000;

    // Any two bytes can look like the start of a frame by chance. Frames that follow each other exactly do not.
    private const int Mp3LeastFrames = 3;

    private const int OggHead = 27;
    private const int OggFlags = 5;
    private const byte OggBegins = 0x02;

    private const int Mp4Head = 8;
    private const int Mp4LongHead = 16;
    private const int Mp4HandlerType = 8;

    private const int WavStart = 12;
    private const int WavPartHead = 8;

    // Whoever writes to a stream does not know the length yet, and leaves 0 or a number near the largest one.
    private const uint WavOpenLength = 0x7FFF_F000;

    private static readonly string[] WavParts =
    [
        "fmt ", "data", "fact", "LIST", "cue ", "smpl", "inst", "bext", "iXML", "id3 ", "ID3 ", "PEAK", "PAD ", "JUNK", "junk",
        "FLLR",
    ];

    // Kilobits per second of layer III, by the number in the head of the frame. The first line is for MPEG 1.
    private static ReadOnlySpan<short> Mp3Rates => [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    private static ReadOnlySpan<short> Mp3LowRates => [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    private static ReadOnlySpan<int> Mp3Samples => [44_100, 48_000, 32_000];

    /// <summary>Returns one of the kinds in <see cref="FileKinds"/>, or nothing.</summary>
    public static string? Read(ReadOnlySpan<byte> sound) =>
        sound.StartsWith("RIFF"u8) ? (IsWav(sound) ? FileKinds.Wav : null)
        : sound.StartsWith("OggS"u8) ? (IsOgg(sound) ? FileKinds.Ogg : null)
        : sound.Length > Mp4Head && sound[4..].StartsWith("ftyp"u8) ? (IsMp4(sound) ? FileKinds.Mp4 : null)
        : IsMp3(sound) ? FileKinds.Mp3
        : null;

    /// <summary>
    /// Each part is a name, a length and the content, filled up to an even length. Only known parts are allowed, and the
    /// format comes before the sound. Some programs leave the filling byte of the last part out. A sound without a length
    /// runs to the end of the file.
    /// </summary>
    private static bool IsWav(ReadOnlySpan<byte> sound)
    {
        if (sound.Length < WavStart || !sound[8..].StartsWith("WAVE"u8))
        {
            return false;
        }

        var declared = BinaryPrimitives.ReadUInt32LittleEndian(sound[4..]);
        var isStream = declared is 0 or >= WavOpenLength;
        var length = sound.Length - WavPartHead;
        var hasFormat = false;
        var hasSound = false;
        var isFilled = true;
        var rest = sound[WavStart..];
        while (rest.Length >= WavPartHead)
        {
            if (!WavParts.Contains(Encoding.ASCII.GetString(rest[..4])))
            {
                return false;
            }

            long part = BinaryPrimitives.ReadUInt32LittleEndian(rest[4..]);
            var isSound = rest.StartsWith("data"u8);
            if (isSound && (part >= WavOpenLength || (part == 0 && isStream)))
            {
                return hasFormat && (isStream || declared == length);
            }

            isFilled = part % 2 == 0 || WavPartHead + part < rest.Length;
            var whole = WavPartHead + part + (isFilled ? part % 2 : 0);
            if (whole > rest.Length)
            {
                return false;
            }

            hasFormat |= rest.StartsWith("fmt "u8);
            hasSound |= hasFormat && isSound;
            rest = rest[(int)whole..];
        }

        return hasSound && rest.IsEmpty && (isStream || declared == length || (!isFilled && declared == length + 1));
    }

    /// <summary>The file is a row of pages. The first page of each stream says what the stream is.</summary>
    private static bool IsOgg(ReadOnlySpan<byte> sound)
    {
        var rest = sound;
        while (!rest.IsEmpty)
        {
            var page = rest;
            if (rest.Length < OggHead || !rest.StartsWith("OggS"u8) || rest.Length < OggHead + rest[OggHead - 1])
            {
                return false;
            }

            var pieces = rest.Slice(OggHead, rest[OggHead - 1]);
            var length = 0;
            foreach (var piece in pieces)
            {
                length += piece;
            }

            rest = rest[(OggHead + pieces.Length)..];
            if (length > rest.Length)
            {
                return false;
            }

            var content = rest[..length];
            if ((page[OggFlags] & OggBegins) != 0 && !content.StartsWith("OpusHead"u8) && !content.StartsWith("\u0001vorbis"u8))
            {
                return false;
            }

            rest = rest[length..];
        }

        return (sound[OggFlags] & OggBegins) != 0;
    }

    /// <summary>The file is a tree of boxes. Every track names its kind, and all of them have to be sound.</summary>
    private static bool IsMp4(ReadOnlySpan<byte> sound)
    {
        var tracks = 0;
        var rest = sound;
        while (!rest.IsEmpty)
        {
            if (!TryTakeBox(ref rest, out var name, out var content)
                || (name.SequenceEqual("moov"u8) && !HasOnlySound(content, ref tracks)))
            {
                return false;
            }
        }

        return tracks > 0;
    }

    private static bool HasOnlySound(ReadOnlySpan<byte> movie, ref int tracks)
    {
        while (!movie.IsEmpty)
        {
            if (!TryTakeBox(ref movie, out var name, out var track))
            {
                return false;
            }

            if (name.SequenceEqual("trak"u8))
            {
                if (!TryFind(track, "mdia"u8, out var media) || !TryFind(media, "hdlr"u8, out var handler)
                    || handler.Length < Mp4Head || !handler[Mp4HandlerType..].StartsWith("soun"u8))
                {
                    return false;
                }

                tracks++;
            }
        }

        return true;
    }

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
        if (rest.Length < Mp4Head)
        {
            return false;
        }

        ulong length = BinaryPrimitives.ReadUInt32BigEndian(rest);
        var head = length == 1 ? Mp4LongHead : Mp4Head;
        if (rest.Length < head)
        {
            return false;
        }

        length = length switch
        {
            0 => (ulong)rest.Length,
            1 => BinaryPrimitives.ReadUInt64BigEndian(rest[Mp4Head..]),
            _ => length,
        };
        if (length < (ulong)head || length > (ulong)rest.Length)
        {
            return false;
        }

        name = rest[4..Mp4Head];
        content = rest[head..(int)length];
        rest = rest[(int)length..];
        return true;
    }

    private static bool IsMp3(ReadOnlySpan<byte> sound)
    {
        var rest = sound;
        if (rest.StartsWith("ID3"u8))
        {
            if (rest.Length < Mp3TagHead)
            {
                return false;
            }

            // Seven bits of each byte count, so that the length never looks like the start of a frame.
            var tag = Mp3TagHead + ((rest[6] & 0x7F) << 21 | (rest[7] & 0x7F) << 14 | (rest[8] & 0x7F) << 7 | (rest[9] & 0x7F))
                + ((rest[5] & Mp3HasFooter) != 0 ? Mp3TagFooter : 0);
            if (tag > rest.Length)
            {
                return false;
            }

            rest = rest[tag..];
        }

        rest = WithoutLastTags(rest);
        var frames = 0;
        while (!rest.IsEmpty)
        {
            var length = Mp3FrameLength(rest);
            if (length == 0)
            {
                return false;
            }

            if (length > rest.Length)
            {
                // A recording that was broken off ends in the middle of a frame.
                break;
            }

            rest = rest[length..];
            frames++;
        }

        return frames >= Mp3LeastFrames;
    }

    /// <summary>Takes off the tags that can stand behind the last frame: ID3 of the first version, and APE.</summary>
    private static ReadOnlySpan<byte> WithoutLastTags(ReadOnlySpan<byte> sound)
    {
        while (true)
        {
            if (sound.Length >= Mp3OldTag && sound[^Mp3OldTag..].StartsWith("TAG"u8))
            {
                sound = sound[..^Mp3OldTag];
                continue;
            }

            if (sound.Length < Mp3ApeTag || !sound[^Mp3ApeTag..].StartsWith("APETAGEX"u8))
            {
                return sound;
            }

            // The tag names the length of its entries and its end. Its head comes on top of that, when it has one.
            var end = sound[^Mp3ApeTag..];
            long length = BinaryPrimitives.ReadUInt32LittleEndian(end[Mp3ApeSize..]);
            length += (BinaryPrimitives.ReadUInt32LittleEndian(end[Mp3ApeFlags..]) & Mp3ApeHasHead) != 0 ? Mp3ApeTag : 0;
            if (length < Mp3ApeTag || length > sound.Length)
            {
                return sound;
            }

            sound = sound[..^(int)length];
        }
    }

    /// <summary>Returns 0 when no frame of layer III starts here.</summary>
    private static int Mp3FrameLength(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < Mp3FrameHead || frame[0] != 0xFF || (frame[1] & 0xE0) != 0xE0)
        {
            return 0;
        }

        var version = (frame[1] >> 3) & 0b11;
        var layer = (frame[1] >> 1) & 0b11;
        var rate = frame[2] >> 4;
        var samples = (frame[2] >> 2) & 0b11;
        var filling = (frame[2] >> 1) & 1;
        if (version == 1 || layer != 1 || rate is 0 or 15 || samples == 3)
        {
            return 0;
        }

        // Version 3 is MPEG 1, 2 is MPEG 2 with half of its samples, and 0 is MPEG 2.5 with a quarter.
        return version == 3
            ? (144_000 * Mp3Rates[rate] / Mp3Samples[samples]) + filling
            : (72_000 * Mp3LowRates[rate] / (Mp3Samples[samples] / (version == 2 ? 2 : 4))) + filling;
    }
}
