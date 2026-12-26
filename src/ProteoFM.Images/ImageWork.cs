using System.Buffers.Binary;
using SkiaSharp;

namespace ProteoFM.Images;

/// <summary>
/// Decodes an image and encodes it again. Only the pixels survive, so the place where a photo was taken and anything
/// hidden behind the image are gone. This runs in the child process only.
/// </summary>
internal static class ImageWork
{
    private const int Quality = 90;
    private const int PreviewQuality = 80;

    /// <summary>Writes the new image and its preview only when both are ready.</summary>
    /// <returns>The exit code of the process.</returns>
    public static DecodingState Run(string task, Stream input, Stream output)
    {
        using var data = SKData.Create(input);
        using var codec = data is null ? null : SKCodec.Create(data);
        var format = FormatOf(task);
        if (codec is null || codec.EncodedFormat != format)
        {
            return DecodingState.WrongType;
        }

        var size = codec.Info.Size;
        if ((long)size.Width * size.Height > ImageProtocol.MostPixels)
        {
            return DecodingState.TooManyPixels;
        }

        // The colors move to sRGB, because the profile that explains them is not kept.
        using var space = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, space);
        using var decoded = new SKBitmap(info);
        if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            return DecodingState.WrongType;
        }

        // Without this, each drawing works on a copy of the pixels.
        decoded.SetImmutable();
        var scale = Math.Min(1f, (float)ImageProtocol.LongestPreviewSide / Math.Max(size.Width, size.Height));
        if (task == ImageProtocol.PrintTask)
        {
            // Paper is white, and a signature has no background of its own.
            using var printed = Draw(decoded, codec.EncodedOrigin, scale, SKColors.White);
            WritePixels(printed, output);
            return DecodingState.Done;
        }

        using var small = Draw(decoded, codec.EncodedOrigin, scale, SKColors.Transparent);
        using var full = Draw(decoded, codec.EncodedOrigin, 1, SKColors.Transparent);

        // Encoding needs the memory that the decoded image takes.
        decoded.Dispose();
        using var image = Encode(full, format, Quality);
        using var preview = Encode(small, SKEncodedImageFormat.Webp, PreviewQuality);
        if (image.Size > ImageProtocol.LargestImage)
        {
            return DecodingState.TooLarge;
        }

        Span<byte> length = stackalloc byte[ImageProtocol.LengthSize];
        BinaryPrimitives.WriteInt32BigEndian(length, (int)image.Size);
        output.Write(length);
        output.Write(image.AsSpan());
        output.Write(preview.AsSpan());
        return DecodingState.Done;
    }

    private static SKEncodedImageFormat FormatOf(string task) => task switch
    {
        "jpeg" => SKEncodedImageFormat.Jpeg,
        "png" => SKEncodedImageFormat.Png,
        "webp" or ImageProtocol.PrintTask => SKEncodedImageFormat.Webp,
        _ => throw new ArgumentOutOfRangeException(nameof(task)),
    };

    private static void WritePixels(SKBitmap bitmap, Stream output)
    {
        Span<byte> head = stackalloc byte[ImageProtocol.PrintHeadSize];
        BinaryPrimitives.WriteInt32BigEndian(head, bitmap.Width);
        BinaryPrimitives.WriteInt32BigEndian(head[sizeof(int)..], bitmap.Height);
        output.Write(head);
        output.Write(bitmap.GetPixelSpan());
    }

    private static SKBitmap Draw(SKBitmap source, SKEncodedOrigin origin, float scale, SKColor background)
    {
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var isTurned = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var target = new SKBitmap(source.Info.WithSize(isTurned ? height : width, isTurned ? width : height));
        using var canvas = new SKCanvas(target);
        canvas.Clear(background);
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

    private static SKData Encode(SKBitmap bitmap, SKEncodedImageFormat format, int quality) =>
        bitmap.Encode(format, quality)
        ?? throw new InvalidOperationException($"The image could not be encoded as {format}.");
}
