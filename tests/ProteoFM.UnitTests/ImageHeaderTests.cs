using System.Buffers.Binary;
using ProteoFM.Modules.Files;
using SkiaSharp;

namespace ProteoFM.UnitTests;

/// <summary>The size that is read without decoding must be the only one that the image can have.</summary>
public sealed class ImageHeaderTests
{
    private const int Width = 9;
    private const int Height = 5;

    // The places of the parts in a file, behind its first bytes.
    private const int JpegParts = 2;
    private const int PngParts = 8;
    private const int PngFrame = 12;
    private const int WebpParts = 12;
    private const int WebpHead = 8;

    // Belongs among the pixels and nowhere else.
    private const int Divider = 0xD0;

    // A red photo in several scans, 9 by 5.
    private static readonly byte[] Progressive = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDABsSFBcUERsXFhceHBsgKEIrKCUlKFE6PTBCYFVlZF9VXVtqeJmBanGQc1tdhbWGkJ6j"
        + "q62rZ4C8ybqmx5moq6T/2wBDARweHigjKE4rK06kbl1upKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSkpKSk"
        + "pKSkpKSkpKT/wgARCAAFAAkDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAP/xAAVAQEBAAAAAAAAAAAAAAAAAAADBP/a"
        + "AAwDAQACEAMQAAABgDs//8QAFBABAAAAAAAAAAAAAAAAAAAAEP/aAAgBAQABBQI//8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgB"
        + "AwEBPwF//8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgBAgEBPwF//8QAFBABAAAAAAAAAAAAAAAAAAAAEP/aAAgBAQAGPwI//8QA"
        + "FBABAAAAAAAAAAAAAAAAAAAAEP/aAAgBAQABPyE//9oADAMBAAIAAwAAABAD/8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgBAwEB"
        + "PxB//8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgBAgEBPxB//8QAFBABAAAAAAAAAAAAAAAAAAAAEP/aAAgBAQABPxA//9k=");

    private static readonly byte[] Jpeg = Draw(SKEncodedImageFormat.Jpeg);
    private static readonly byte[] Png = Draw(SKEncodedImageFormat.Png);
    private static readonly byte[] Webp = Draw(SKEncodedImageFormat.Webp);

    [Fact]
    public void OrdinaryImagesPass()
    {
        var lossless = Draw(SKEncodedImageFormat.Webp, 100);
        byte[] note = [.. "Exif\0\0"u8, .. Jpeg];

        AssertSize("image/jpeg", Jpeg);
        AssertSize("image/jpeg", Progressive);
        AssertSize("image/jpeg", Insert(Jpeg, JpegParts, JpegPart(0xE1, note)));
        AssertSize("image/jpeg", Insert(Progressive, JpegParts, JpegPart(0xE1, note)));
        AssertSize("image/jpeg", Insert(Jpeg, Jpeg.Length - 2, JpegPart(0xFE, "end"u8)));
        AssertSize("image/png", Png);
        AssertSize("image/png", Insert(Png, Png.Length - PngFrame, PngPart("tEXt", "a\0b"u8)));
        AssertSize("image/webp", Webp);
        AssertSize("image/webp", lossless);
        AssertSize("image/webp", WebpOf(Canvas(Width, Height), WebpPart("ICCP", [1]), Webp[WebpParts..]));
        AssertSize("image/webp", WebpOf(Canvas(Width, Height), WebpPart("ALPH", [0, 1]), Webp[WebpParts..]));
        AssertSize("image/webp", WebpOf(Canvas(Width, Height), lossless[WebpParts..], WebpPart("EXIF", [1])));
    }

    [Fact]
    public void APhotoHasOneFrameAndItComesBeforeTheScan()
    {
        var place = Find(Jpeg, 0xC0);
        var length = 2 + BinaryPrimitives.ReadUInt16BigEndian(Jpeg.AsSpan(place + 2));
        var frame = Jpeg[place..(place + length)];
        byte[] without = [.. Jpeg[..place], .. Jpeg[(place + length)..]];
        var scan = Find(Jpeg, 0xDA);

        AssertRefused(Insert(Jpeg, place, frame));
        AssertRefused(Insert(Jpeg, place, [.. frame[..1], 0xC2, .. frame[2..]]));
        AssertRefused(Insert(Jpeg, Jpeg.Length - 2, frame));
        AssertRefused(Insert(without, without.Length - 2, frame));
        AssertRefused(without);
        AssertRefused([.. Jpeg[..scan], 0xFF, 0xD9]);
        AssertRefused([.. Jpeg[..(place + 9)], 9, .. Jpeg[(place + 10)..]]);
    }

    [Theory]
    [InlineData(0x01)]
    [InlineData(0xC3)]
    [InlineData(0xC5)]
    [InlineData(0xC8)]
    [InlineData(0xC9)]
    [InlineData(0xCC)]
    [InlineData(Divider)]
    [InlineData(0xD8)]
    [InlineData(0xDC)]
    [InlineData(0xDE)]
    [InlineData(0xFF)]
    public void AMarkThatReadersTreatInDifferentWaysIsRefused(int kind)
    {
        var part = JpegPart((byte)kind, [0, 1]);

        AssertRefused(Insert(Jpeg, JpegParts, part));
        if (kind != Divider)
        {
            AssertRefused(Insert(Jpeg, Jpeg.Length - 2, part));
        }
    }

    [Fact]
    public void APngHasOneHeaderAtTheStartAndOnePicture()
    {
        var header = Png[PngParts..(PngParts + PngFrame + 13)];
        var end = Png.Length - PngFrame;
        var pixels = PngPart("IDAT", [1]);

        AssertRefused(Insert(Png, PngParts, header));
        AssertRefused(Insert(Png, end, header));
        AssertRefused(Insert(Png, PngParts, PngPart("tEXt", "a\0b"u8)));
        AssertRefused(Insert(Insert(Png, end, pixels), end, PngPart("tEXt", "a\0b"u8)));
        AssertRefused([.. Png[..(PngParts + header.Length)], .. Png[end..]]);
        AssertRefused([.. Png[..end], .. PngPart("IEND", [1])]);
        AssertRefused(Insert(Png, end, Png.AsSpan(end)));
        foreach (var name in new[] { "acTL", "fcTL", "fdAT" })
        {
            AssertRefused(Insert(Png, PngParts + header.Length, PngPart(name, [1])));
        }
    }

    [Fact]
    public void AWebpHasOnePictureAsLargeAsItsCanvas()
    {
        var picture = Webp[WebpParts..];
        var lossless = Draw(SKEncodedImageFormat.Webp, 100)[WebpParts..];
        var moving = Canvas(Width, Height);
        moving[WebpHead] = 0x02;

        AssertRefused(WebpOf(Canvas(Width + 1, Height), picture));
        AssertRefused(WebpOf(Canvas(Width, Height - 1), picture));
        AssertRefused(WebpOf(Canvas(Width, Height)));
        AssertRefused(WebpOf(Canvas(Width, Height), Canvas(Width, Height), picture));
        AssertRefused(WebpOf(Canvas(Width, Height), picture, picture));
        AssertRefused(WebpOf(Canvas(Width, Height), picture, lossless));
        AssertRefused(WebpOf(picture, picture));
        AssertRefused(WebpOf(picture, Canvas(Width, Height)));
        AssertRefused(WebpOf(picture, WebpPart("EXIF", [1])));
        AssertRefused(WebpOf(WebpPart("EXIF", [1]), picture));
        AssertRefused(WebpOf(Canvas(Width, Height), WebpPart("ALPH", [1]), lossless));
        AssertRefused(WebpOf(Canvas(Width, Height), WebpPart("ANIM", [1]), picture));
        AssertRefused(WebpOf(Canvas(Width, Height), WebpPart("ANMF", picture), picture));
        AssertRefused(WebpOf(moving, picture));
    }

    [Fact]
    public void NothingFollowsAndNothingIsMissing()
    {
        foreach (var image in new[] { Jpeg, Progressive, Png, Webp })
        {
            AssertRefused([.. image, 0]);
            AssertRefused([.. image, .. image]);
            for (var length = 0; length < image.Length; length++)
            {
                AssertRefused(image[..length]);
            }
        }
    }

    private static void AssertSize(string type, byte[] image) =>
        Assert.Equal(new ImageHeader(type, Width, Height), ImageHeader.Read(image));

    private static void AssertRefused(byte[] image) => Assert.Null(ImageHeader.Read(image));

    private static byte[] Draw(SKEncodedImageFormat format, int quality = 90)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.Red);
        using var data = bitmap.Encode(format, quality);
        return data.ToArray();
    }

    private static byte[] Insert(byte[] image, int place, ReadOnlySpan<byte> part) =>
        [.. image[..place], .. part, .. image[place..]];

    private static int Find(byte[] jpeg, byte kind)
    {
        var place = JpegParts;
        while (jpeg[place + 1] != kind)
        {
            place += 2 + BinaryPrimitives.ReadUInt16BigEndian(jpeg.AsSpan(place + 2));
        }

        return place;
    }

    private static byte[] JpegPart(byte kind, ReadOnlySpan<byte> content)
    {
        var length = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)(content.Length + 2));
        return [0xFF, kind, .. length, .. content];
    }

    // Nobody looks at the checksum here.
    private static byte[] PngPart(string name, ReadOnlySpan<byte> content)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, content.Length);
        return [.. length, .. System.Text.Encoding.ASCII.GetBytes(name), .. content, 0, 0, 0, 0];
    }

    private static byte[] WebpPart(string name, ReadOnlySpan<byte> content)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, content.Length);
        byte[] part = [.. System.Text.Encoding.ASCII.GetBytes(name), .. length, .. content];
        return part.Length % 2 == 0 ? part : [.. part, 0];
    }

    private static byte[] Canvas(int width, int height) =>
        WebpPart("VP8X", [0, 0, 0, 0, (byte)(width - 1), 0, 0, (byte)(height - 1), 0, 0]);

    private static byte[] WebpOf(params byte[][] parts)
    {
        byte[] content = [.. "WEBP"u8, .. parts.SelectMany(part => part)];
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, content.Length);
        return [.. "RIFF"u8, .. length, .. content];
    }
}
