using System.Buffers.Binary;

namespace ProteoFM.Modules.Files;

/// <summary>
/// What an image says about itself. Reads names and numbers at fixed places, follows the lengths of the parts to the
/// end, and decodes nothing.
/// </summary>
internal readonly record struct ImageHeader(string ContentType, int Width, int Height)
{
    private const int PartHead = 8;

    private const int PngSizeStart = 16;
    private const int PngPartFrame = 12;

    private const int WebpStart = 12;
    private const int WebpSmallest = 30;
    private const int WebpSizeMask = 0x3FFF;
    private const int WebpSizeBits = 14;

    private const byte JpegMark = 0xFF;
    private const byte JpegBegin = 0xD8;
    private const byte JpegEnd = 0xD9;
    private const byte JpegScan = 0xDA;
    private const int JpegFrameHead = 9;

    public long Pixels => (long)Width * Height;

    private static ReadOnlySpan<byte> PngStart =>
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Returns nothing when it is none of the kinds, when the size is not where it belongs, or when the image does not
    /// end exactly with the last byte. Something else could hide behind it.
    /// </summary>
    public static ImageHeader? Read(ReadOnlySpan<byte> image)
    {
        var header = image.StartsWith(PngStart) ? ReadPng(image)
            : image.StartsWith("RIFF"u8) ? ReadWebp(image)
            : image.StartsWith((ReadOnlySpan<byte>)[JpegMark, JpegBegin]) ? ReadJpeg(image)
            : null;
        return header is { Width: > 0, Height: > 0 } ? header : null;
    }

    /// <summary>Each part is a length, a name, the content and a checksum. The first one holds the size.</summary>
    private static ImageHeader? ReadPng(ReadOnlySpan<byte> image)
    {
        if (image.Length < PngSizeStart + PartHead || !image[12..].StartsWith("IHDR"u8))
        {
            return null;
        }

        var size = image[PngSizeStart..];
        var rest = image[PngStart.Length..];
        while (rest.Length >= PngPartFrame)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(rest);
            if (length > rest.Length - PngPartFrame)
            {
                return null;
            }

            var isEnd = rest[4..].StartsWith("IEND"u8);
            rest = rest[(PngPartFrame + (int)length)..];
            if (isEnd)
            {
                return rest.IsEmpty
                    ? new ImageHeader(
                        "image/png", BinaryPrimitives.ReadInt32BigEndian(size),
                        BinaryPrimitives.ReadInt32BigEndian(size[sizeof(int)..]))
                    : null;
            }
        }

        return null;
    }

    /// <summary>The file names its own length. The first part has one of three forms, each with its own place for the size.</summary>
    private static ImageHeader? ReadWebp(ReadOnlySpan<byte> image)
    {
        if (image.Length < WebpSmallest || !image[PartHead..].StartsWith("WEBP"u8)
            || BinaryPrimitives.ReadUInt32LittleEndian(image[4..]) != image.Length - PartHead)
        {
            return null;
        }

        const string ContentType = "image/webp";
        var part = image[WebpStart..];
        var content = part[PartHead..];
        if (part.StartsWith("VP8X"u8))
        {
            // Each side less one, in three bytes, behind four bytes of flags.
            return new ImageHeader(ContentType, Read24(content[4..]) + 1, Read24(content[7..]) + 1);
        }

        if (part.StartsWith("VP8L"u8) && content[0] == 0x2F)
        {
            var sides = BinaryPrimitives.ReadInt32LittleEndian(content[1..]);
            return new ImageHeader(
                ContentType, (sides & WebpSizeMask) + 1, ((sides >> WebpSizeBits) & WebpSizeMask) + 1);
        }

        return part.StartsWith("VP8 "u8) && content[3..].StartsWith((ReadOnlySpan<byte>)[0x9D, 0x01, 0x2A])
            ? new ImageHeader(
                ContentType, BinaryPrimitives.ReadUInt16LittleEndian(content[6..]) & WebpSizeMask,
                BinaryPrimitives.ReadUInt16LittleEndian(content[8..]) & WebpSizeMask)
            : null;

        static int Read24(ReadOnlySpan<byte> bytes) => bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);
    }

    /// <summary>Each part is a mark and a length. Behind the head of a scan are pixels, up to the next mark.</summary>
    private static ImageHeader? ReadJpeg(ReadOnlySpan<byte> image)
    {
        ImageHeader? header = null;
        var rest = image[2..];
        while (rest.Length >= 2 && rest[0] == JpegMark)
        {
            var kind = rest[1];
            if (kind == JpegEnd)
            {
                return rest.Length == 2 ? header : null;
            }

            if (rest.Length < JpegFrameHead)
            {
                return null;
            }

            // C4, C8 and CC lie among the kinds of frames and are none.
            if (kind is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                header = new ImageHeader(
                    "image/jpeg", BinaryPrimitives.ReadUInt16BigEndian(rest[7..]),
                    BinaryPrimitives.ReadUInt16BigEndian(rest[5..]));
            }

            var next = 2 + BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (next > rest.Length)
            {
                return null;
            }

            rest = rest[next..];
            if (kind == JpegScan)
            {
                rest = rest[LengthOfPixels(rest)..];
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
