using System.Buffers.Binary;

namespace ProteoFM.Modules.Files;

/// <summary>What the first bytes of an image say. Reads numbers at fixed places and decodes nothing.</summary>
internal readonly record struct ImageHeader(string ContentType, int Width, int Height)
{
    private const int ShortestWebp = 30;
    private const int WebpSizeMask = 0x3FFF;
    private const int WebpSizeBits = 14;
    private const byte JpegMark = 0xFF;
    private const byte JpegScan = 0xDA;
    private const int JpegSizeEnd = 9;

    public long Pixels => (long)Width * Height;

    private static ReadOnlySpan<byte> PngStart =>
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R'];

    /// <summary>Returns nothing when it is none of the kinds, or when the size is not where it belongs.</summary>
    public static ImageHeader? Read(ReadOnlySpan<byte> image)
    {
        if (image.StartsWith(PngStart))
        {
            return ReadPng(image[PngStart.Length..]);
        }

        if (image.Length >= ShortestWebp && image.StartsWith("RIFF"u8) && image[8..].StartsWith("WEBP"u8))
        {
            return ReadWebp(image[12..]);
        }

        return image.StartsWith((ReadOnlySpan<byte>)[JpegMark, 0xD8]) ? ReadJpeg(image[2..]) : null;
    }

    private static ImageHeader? ReadPng(ReadOnlySpan<byte> size) =>
        size.Length >= 2 * sizeof(int)
            ? new ImageHeader(
                "image/png", BinaryPrimitives.ReadInt32BigEndian(size),
                BinaryPrimitives.ReadInt32BigEndian(size[sizeof(int)..])).Checked()
            : null;

    /// <summary>The first part of the file has a name, a length and then, in one of three forms, the size.</summary>
    private static ImageHeader? ReadWebp(ReadOnlySpan<byte> part)
    {
        const string ContentType = "image/webp";
        var content = part[8..];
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
                BinaryPrimitives.ReadUInt16LittleEndian(content[8..]) & WebpSizeMask).Checked()
            : null;

        static int Read24(ReadOnlySpan<byte> bytes) => bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);
    }

    /// <summary>A JPEG is a list of parts with their lengths. One of them, before the pixels, holds the size.</summary>
    private static ImageHeader? ReadJpeg(ReadOnlySpan<byte> rest)
    {
        while (rest.Length >= JpegSizeEnd && rest[0] == JpegMark && rest[1] != JpegScan)
        {
            // C4, C8 and CC lie among the kinds of frames and are none.
            if (rest[1] is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return new ImageHeader(
                    "image/jpeg", BinaryPrimitives.ReadUInt16BigEndian(rest[7..]),
                    BinaryPrimitives.ReadUInt16BigEndian(rest[5..])).Checked();
            }

            var next = 2 + BinaryPrimitives.ReadUInt16BigEndian(rest[2..]);
            if (next > rest.Length)
            {
                return null;
            }

            rest = rest[next..];
        }

        return null;
    }

    private ImageHeader? Checked() => Width > 0 && Height > 0 ? this : null;
}
