using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Small files for uploads.</summary>
internal static class TestImages
{
    /// <summary>Stands in the camera notes of <see cref="Photo"/>, like the place of a real one.</summary>
    public const string Secret = "GPS 41.0082 N 28.9784 E";

    public static byte[] Pdf => "%PDF-1.7\n%%EOF"u8.ToArray();

    /// <summary>One page of an Ogg file with the first words of an Opus stream.</summary>
    public static byte[] Sound => [.. "OggS"u8, 0, 2, .. new byte[20], 1, 8, .. "OpusHead"u8];

    /// <summary>The smallest container with one track. Nobody could play it.</summary>
    public static byte[] Film(string track = "vide") =>
    [
        .. Box("ftyp", "isom"u8),
        .. Box("moov", Box("trak", Box("mdia", Box("hdlr", [.. new byte[8], .. Encoding.ASCII.GetBytes(track), .. new byte[12]])))),
    ];

    public static byte[] Create(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.White);
        using var data = bitmap.Encode(format, 90);
        return data.ToArray();
    }

    /// <summary>A photo, 40 wide and 20 high, whose camera noted that it has to be turned by a quarter.</summary>
    public static byte[] Photo()
    {
        var plain = Create(40, 20, SKEncodedImageFormat.Jpeg);
        var text = Encoding.ASCII.GetBytes(Secret + '\0');
        var notes = new List<byte>();
        notes.AddRange("Exif\0\0II*\0"u8);
        Add32(8);
        Add16(2);

        // The description, as text behind the list of notes.
        Add16(0x010E);
        Add16(2);
        Add32(text.Length);
        Add32(8 + 2 + (2 * 12) + 4);

        // The orientation: the top of the picture is on the right.
        Add16(0x0112);
        Add16(3);
        Add32(1);
        Add32(6);
        Add32(0);
        notes.AddRange(text);

        var length = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)(notes.Count + 2));
        return [.. plain[..2], 0xFF, 0xE1, .. length, .. notes, .. plain[2..]];

        void Add16(ushort value) => notes.AddRange([(byte)value, (byte)(value >> 8)]);

        void Add32(int value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
            notes.AddRange(bytes);
        }
    }

    public static SKSizeI SizeOf(byte[] image)
    {
        using var bitmap = SKBitmap.Decode(image);
        return new SKSizeI(bitmap.Width, bitmap.Height);
    }

    private static byte[] Box(string name, ReadOnlySpan<byte> content) =>
        [0, 0, 0, (byte)(content.Length + 8), .. Encoding.ASCII.GetBytes(name), .. content];
}
