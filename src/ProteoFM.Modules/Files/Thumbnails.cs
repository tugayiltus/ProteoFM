using ProteoFM.Modules.Platform;
using SkiaSharp;

namespace ProteoFM.Modules.Files;

/// <summary>An image as it is stored.</summary>
internal sealed record PreparedImage(byte[] Content, byte[] Thumbnail);

/// <summary>
/// Decodes images and encodes them again. Only the pixels survive, so the place where a photo was taken and anything
/// hidden behind the image are gone.
/// </summary>
internal static class Thumbnails
{
    public const string ContentType = "image/webp";
    private const long MostPixels = 50_000_000;
    private const int LongestSide = 480;
    private const int Quality = 90;
    private const int ThumbnailQuality = 80;

    // A decoded image takes up to 200 MB, and turning it needs a second one. One at a time keeps the API alive.
    private static readonly SemaphoreSlim Turn = new(1);

    public static async Task<PreparedImage> PrepareAsync(
        byte[] content, string contentType, CancellationToken cancellationToken)
    {
        await Turn.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => Prepare(content, FormatOf(contentType)), cancellationToken);
        }
        finally
        {
            Turn.Release();
        }
    }

    private static SKEncodedImageFormat FormatOf(string contentType) => contentType switch
    {
        "image/jpeg" => SKEncodedImageFormat.Jpeg,
        "image/png" => SKEncodedImageFormat.Png,
        "image/webp" => SKEncodedImageFormat.Webp,
        _ => throw new ArgumentOutOfRangeException(nameof(contentType)),
    };

    private static PreparedImage Prepare(byte[] content, SKEncodedImageFormat format)
    {
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat != format)
        {
            throw WrongType();
        }

        var size = codec.Info.Size;
        if ((long)size.Width * size.Height > MostPixels)
        {
            throw new RejectedException(RejectionKind.Invalid, "file.dimensions");
        }

        // The colors move to sRGB, because the profile that explains them is not kept.
        using var space = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, space);
        using var decoded = new SKBitmap(info);
        if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            throw WrongType();
        }

        using var full = Draw(decoded, codec.EncodedOrigin, 1);
        var scale = Math.Min(1f, (float)LongestSide / Math.Max(size.Width, size.Height));
        using var small = Draw(decoded, codec.EncodedOrigin, scale);
        return new PreparedImage(Encode(full, format, Quality), Encode(small, SKEncodedImageFormat.Webp, ThumbnailQuality));
    }

    /// <summary>Draws the image the way up that the camera noted, because the note itself is not kept.</summary>
    private static SKBitmap Draw(SKBitmap source, SKEncodedOrigin origin, float scale)
    {
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var isTurned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var target = new SKBitmap(source.Info.WithSize(isTurned ? height : width, isTurned ? width : height));
        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);
        canvas.SetMatrix(MatrixOf(origin, width, height));
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(
            image, SKRect.Create(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return target;
    }

    // Columns: scale x, skew x, move x, skew y, scale y, move y, and the last row that stays the same.
    private static SKMatrix MatrixOf(SKEncodedOrigin origin, float width, float height) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
        _ => SKMatrix.Identity,
    };

    private static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format, int quality)
    {
        using var data = bitmap.Encode(format, quality)
            ?? throw new InvalidOperationException($"The image could not be encoded as {format}.");
        return data.ToArray();
    }

    private static RejectedException WrongType() => new(RejectionKind.Invalid, "file.type");
}
