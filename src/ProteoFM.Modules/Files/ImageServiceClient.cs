using System.Buffers.Binary;
using System.Net;
using Microsoft.Extensions.Logging;
using ProteoFM.Images;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>An image as it is stored.</summary>
public sealed record PreparedImage(byte[] Content, byte[] Thumbnail);

/// <summary>The pixels of a small picture, row by row: red, green, blue and one byte that says nothing.</summary>
public sealed record PicturePixels(int Width, int Height, ReadOnlyMemory<byte> Pixels);

/// <summary>
/// Lets the image service decode an image and encode it again. A broken image can take that service over, so its answer
/// is checked like the upload of a stranger. Nothing here decodes an image, also not when the service is away.
/// </summary>
public sealed partial class ImageServiceClient(
    HttpClient http, ImageTurns turns, ILogger<ImageServiceClient> logger)
{
    /// <param name="tenantId">Whose turn it is. The service does not get it.</param>
    /// <param name="content">The image as it was sent.</param>
    /// <param name="contentType">What the sender says that it is.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    /// <exception cref="RejectedException">The image was refused, or the service cannot be used.</exception>
    public async Task<PreparedImage> PrepareAsync(
        Guid tenantId, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(contentType);
        using var turn = turns.Take(tenantId);
        return await SendAsync(
            ImageProtocol.Tasks[contentType], content, answer => Read(answer, contentType), RefusalOf, cancellationToken);
    }

    /// <summary>Asks for the pixels of a stored preview, which a PDF can draw without decoding anything.</summary>
    /// <param name="preview">The preview as it was stored. The scanner has passed it.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    /// <exception cref="RejectedException">The service cannot be used.</exception>
    public Task<PicturePixels> ReadPixelsAsync(byte[] preview, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preview);

        // The service made this preview itself. That it refuses it now is not a mistake of the person who prints.
        return SendAsync(
            ImageProtocol.PrintTask, preview, ReadPixels,
            reason => reason == ImageProtocol.Busy ? RefusalOf(reason) : Unusable("refused a stored preview"),
            cancellationToken);
    }

    private async Task<T> SendAsync<T>(
        string task, byte[] content, Func<byte[], T> read, Func<string, RejectedException> refuse,
        CancellationToken cancellationToken)
    {
        var address = new Uri(ImageProtocol.Path + task, UriKind.Relative);
        try
        {
            using var body = new ByteArrayContent(content);
            using var response = await http.PostAsync(address, body, cancellationToken);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => read(await response.Content.ReadAsByteArrayAsync(cancellationToken)),
                HttpStatusCode.UnprocessableEntity or HttpStatusCode.ServiceUnavailable =>
                    throw refuse(await response.Content.ReadAsStringAsync(cancellationToken)),
                _ => throw Unusable($"status {(int)response.StatusCode}"),
            };
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && error
            is HttpRequestException or IOException or OperationCanceledException)
        {
            LogOutage(logger, error);
            throw Unavailable();
        }
    }

    private PreparedImage Read(byte[] answer, string contentType)
    {
        if (answer.Length <= ImageProtocol.LengthSize)
        {
            throw Unusable("too short");
        }

        var length = BinaryPrimitives.ReadInt32BigEndian(answer);
        var images = answer.AsSpan(ImageProtocol.LengthSize);
        if (length is <= 0 or > ImageProtocol.LargestImage || length >= images.Length
            || images.Length - length > ImageProtocol.LargestPreview)
        {
            throw Unusable("wrong length");
        }

        var image = images[..length];
        var preview = images[length..];
        if (ImageHeader.Read(image) is not { } size || size.ContentType != contentType
            || size.Pixels > ImageProtocol.MostPixels)
        {
            throw Unusable("wrong image");
        }

        if (ImageHeader.Read(preview) is not { ContentType: ImageProtocol.PreviewType } small
            || Math.Max(small.Width, small.Height) > ImageProtocol.LongestPreviewSide)
        {
            throw Unusable("wrong preview");
        }

        return new PreparedImage(image.ToArray(), preview.ToArray());
    }

    private PicturePixels ReadPixels(byte[] answer)
    {
        if (answer.Length <= ImageProtocol.PrintHeadSize)
        {
            throw Unusable("too short");
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(answer);
        var height = BinaryPrimitives.ReadInt32BigEndian(answer.AsSpan(sizeof(int)));
        if (width is <= 0 or > ImageProtocol.LongestPreviewSide || height is <= 0 or > ImageProtocol.LongestPreviewSide
            || answer.Length != ImageProtocol.PrintHeadSize + (width * height * ImageProtocol.PixelSize))
        {
            throw Unusable("wrong pixels");
        }

        return new PicturePixels(width, height, answer.AsMemory(ImageProtocol.PrintHeadSize));
    }

    private RejectedException RefusalOf(string reason) => reason switch
    {
        ImageProtocol.WrongType => new RejectedException(RejectionKind.Invalid, "file.type"),
        ImageProtocol.TooManyPixels => new RejectedException(RejectionKind.Invalid, "file.dimensions"),
        ImageProtocol.TooLarge => new RejectedException(RejectionKind.TooLarge, "file.too_large"),
        ImageProtocol.Busy => new RejectedException(RejectionKind.Unavailable, "file.busy"),
        _ => Unusable("unknown refusal"),
    };

    private RejectedException Unusable(string reason)
    {
        LogWrongAnswer(logger, reason);
        return Unavailable();
    }

    private static RejectedException Unavailable() => new(RejectionKind.Unavailable, "images.unavailable");

    [LoggerMessage(LogLevel.Error, "The image service could not be used.")]
    private static partial void LogOutage(ILogger logger, Exception error);

    [LoggerMessage(LogLevel.Error, "The image service gave an answer that is not allowed: {Reason}.")]
    private static partial void LogWrongAnswer(ILogger logger, string reason);
}
