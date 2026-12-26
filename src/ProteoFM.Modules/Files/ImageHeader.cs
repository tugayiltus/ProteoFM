using System.Buffers.Binary;

namespace ProteoFM.Modules.Files;

/// <summary>
/// What an image says about itself. Follows the parts from the first byte to the last and decodes nothing. An image that
/// two readers could understand in two ways is refused, so that nobody sees another size than the one that was checked.
/// </summary>
public readonly record struct ImageHeader(string ContentType, int Width, int Height)
{
    private const int PartHead = 8;

    private const int PngFrame = 12;
    private const int PngHeaderLength = 13;

    private const int WebpStart = 12;
    private const int WebpCanvasLength = 10;
    private const int WebpSizeMask = 0x3FFF;
    private const int WebpSizeBits = 14;
    private const byte WebpMoves = 0x02;

    private const byte JpegMark = 0xFF;
    private const byte JpegBegin = 0xD8;
    private const byte JpegEnd = 0xD9;
    private const byte JpegScan = 0xDA;
    private const int JpegPartHead = 4;
    private const int JpegFrameLength = 8;
    private const int JpegChannelLength = 3;

    public long Pixels => (long)Width * Height;

    private static ReadOnlySpan<byte> PngStart =>
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Returns nothing when it is none of the kinds, when the size is missing or stands there twice, or when the image
    /// does not end exactly with the last byte. Something else could hide behind it.
    /// </summary>
    public static ImageHeader? Read(ReadOnlySpan<byte> image)
    {
        var header = image.StartsWith(PngStart) ? ReadPng(image[PngStart.Length..])
            : image.StartsWith("RIFF"u8) ? ReadWebp(image)
            : image.StartsWith((ReadOnlySpan<byte>)[JpegMark, JpegBegin]) ? ReadJpeg(image[2..])
            : null;
        return header is { Width: > 0, Height: > 0 } ? header : null;
    }

    /// <summary>
    /// Each part is a length, a name, the content and a checksum. The first one holds the size and comes once. The pixels
    /// stand in one row of parts. A moving picture brings a size for each of its frames.
    /// </summary>
    private static ImageHeader? ReadPng(ReadOnlySpan<byte> rest)
    {
        ImageHeader? header = null;
        var hasPixels = false;
        var arePixelsOver = false;
        while (rest.Length >= PngFrame)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(rest);
            if (length > rest.Length - PngFrame)
            {
                return null;
            }

            var name = rest.Slice(sizeof(uint), sizeof(uint));
            var content = rest.Slice(PartHead, (int)length);
            rest = rest[(PngFrame + (int)length)..];
            var isPixels = name.SequenceEqual("IDAT"u8);
            if (name.SequenceEqual("IHDR"u8) == header is not null || (isPixels && arePixelsOver)
                || name.SequenceEqual("acTL"u8) || name.SequenceEqual("fcTL"u8) || name.SequenceEqual("fdAT"u8))
            {
                return null;
            }

            if (header is null)
            {
                if (content.Length != PngHeaderLength)
                {
                    return null;
                }

                header = new ImageHeader(
                    "image/png", BinaryPrimitives.ReadInt32BigEndian(content),
                    BinaryPrimitives.ReadInt32BigEndian(content[sizeof(int)..]));
            }

            if (name.SequenceEqual("IEND"u8))
            {
                return hasPixels && content.IsEmpty && rest.IsEmpty ? header : null;
            }

            arePixelsOver = hasPixels && !isPixels;
            hasPixels |= isPixels;
        }

        return null;
    }

    /// <summary>
    /// The file names its own length and has either one picture and nothing else, or a canvas with one picture of the same
    /// size and known notes.
    /// </summary>
    private static ImageHeader? ReadWebp(ReadOnlySpan<byte> image)
    {
        if (image.Length < WebpStart || !image[PartHead..].StartsWith("WEBP"u8)
            || BinaryPrimitives.ReadUInt32LittleEndian(image[sizeof(uint)..]) != image.Length - PartHead)
        {
            return null;
        }

        ImageHeader? canvas = null;
        ImageHeader? picture = null;
        var hasAlpha = false;
        var isFirst = true;
        var rest = image[WebpStart..];
        while (!rest.IsEmpty)
        {
            if (rest.Length < PartHead)
            {
                return null;
            }

            // A part with an odd length is filled up with one byte.
            var length = BinaryPrimitives.ReadUInt32LittleEndian(rest[sizeof(uint)..]);
            var filled = (long)length + (length & 1);
            if (filled > rest.Length - PartHead)
            {
                return null;
            }

            var name = rest[..sizeof(uint)];
            var content = rest.Slice(PartHead, (int)length);
            rest = rest[(PartHead + (int)filled)..];
            var isLossless = name.SequenceEqual("VP8L"u8);
            if (isLossless || name.SequenceEqual("VP8 "u8))
            {
                if (picture is not null || (isLossless && hasAlpha) || (!isFirst && canvas is null))
                {
                    return null;
                }

                picture = isLossless ? ReadLossless(content) : ReadLossy(content);
                if (picture is null)
                {
                    return null;
                }
            }
            else if (isFirst)
            {
                canvas = name.SequenceEqual("VP8X"u8) ? ReadCanvas(content) : null;
                if (canvas is null)
                {
                    return null;
                }
            }
            else if (name.SequenceEqual("ALPH"u8) && picture is null && !hasAlpha)
            {
                hasAlpha = true;
            }
            else if (canvas is null || !(name.SequenceEqual("ICCP"u8) || name.SequenceEqual("EXIF"u8)
                || name.SequenceEqual("XMP "u8)))
            {
                return null;
            }

            isFirst = false;
        }

        return canvas is null || canvas == picture ? picture : null;
    }

    private static ImageHeader? ReadCanvas(ReadOnlySpan<byte> content)
    {
        // Each side less one, in three bytes, behind four bytes of flags.
        return content.Length == WebpCanvasLength && (content[0] & WebpMoves) == 0
            ? new ImageHeader("image/webp", Read24(content[4..]) + 1, Read24(content[7..]) + 1)
            : null;

        static int Read24(ReadOnlySpan<byte> bytes) => bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);
    }

    private static ImageHeader? ReadLossless(ReadOnlySpan<byte> content)
    {
        if (content.Length < 5 || content[0] != 0x2F)
        {
            return null;
        }

        var sides = BinaryPrimitives.ReadInt32LittleEndian(content[1..]);
        return new ImageHeader(
            "image/webp", (sides & WebpSizeMask) + 1, ((sides >> WebpSizeBits) & WebpSizeMask) + 1);
    }

    private static ImageHeader? ReadLossy(ReadOnlySpan<byte> content) =>
        content.Length >= 10 && content[3..].StartsWith((ReadOnlySpan<byte>)[0x9D, 0x01, 0x2A])
            ? new ImageHeader(
                "image/webp", BinaryPrimitives.ReadUInt16LittleEndian(content[6..]) & WebpSizeMask,
                BinaryPrimitives.ReadUInt16LittleEndian(content[8..]) & WebpSizeMask)
            : null;

    /// <summary>
    /// Each part is a mark and a length. Behind the head of a scan are pixels, up to the next mark. Exactly one frame
    /// comes before the first scan. Only the marks of an ordinary photo pass: others change the size later, or are
    /// skipped by one reader and not by the next.
    /// </summary>
    private static ImageHeader? ReadJpeg(ReadOnlySpan<byte> rest)
    {
        ImageHeader? header = null;
        var hasScan = false;
        while (rest.Length >= 2 && rest[0] == JpegMark)
        {
            var kind = rest[1];
            if (kind == JpegEnd)
            {
                return hasScan && rest.Length == 2 ? header : null;
            }

            if (rest.Length < JpegPartHead)
            {
                return null;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (length < 2 || length > rest.Length - 2)
            {
                return null;
            }

            var content = rest[JpegPartHead..(2 + length)];
            rest = rest[(2 + length)..];
            switch (kind)
            {
                // The frame: in one go, with more colours, or progressive.
                case 0xC0 or 0xC1 or 0xC2 when header is null && length >= JpegFrameLength
                    && length == JpegFrameLength + (JpegChannelLength * content[5]):
                    header = new ImageHeader(
                        "image/jpeg", BinaryPrimitives.ReadUInt16BigEndian(content[3..]),
                        BinaryPrimitives.ReadUInt16BigEndian(content[1..]));
                    break;
                case JpegScan when header is not null:
                    hasScan = true;
                    rest = rest[LengthOfPixels(rest)..];
                    break;

                // Tables, the distance of the dividers, notes of programs and comments.
                case 0xC4 or 0xDB or 0xDD or (>= 0xE0 and <= 0xEF) or 0xFE:
                    break;
                default:
                    return null;
            }
        }

        return null;
    }

    /// <summary>Among the pixels, a mark followed by zero is a pixel, and D0 to D7 only divide them.</summary>
    private static int LengthOfPixels(ReadOnlySpan<byte> rest)
    {
        var length = 0;
        while (rest[length..].IndexOf(JpegMark) is >= 0 and var step)
        {
            length += step;
            if (length + 1 < rest.Length && rest[length + 1] is not (0 or (>= 0xD0 and <= 0xD7)))
            {
                return length;
            }

            length = Math.Min(length + 2, rest.Length);
        }

        return rest.Length;
    }
}
