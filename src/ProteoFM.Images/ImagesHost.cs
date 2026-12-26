namespace ProteoFM.Images;

/// <summary>
/// Composes the image service. It knows no organization, no person and no file name, and it needs no setting.
/// </summary>
public static class ImagesHost
{
    // A broken image could take over this process. What it does not have cannot be taken.
    private static readonly string[] ForeignSettings = ["Database", "DataProtection", "Mail", "Storage"];

    /// <exception cref="InvalidOperationException">The process was given access to something it must not reach.</exception>
    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        if (ForeignSettings.FirstOrDefault(name => builder.Configuration.GetSection(name).Exists()) is { } foreign)
        {
            throw new InvalidOperationException($"The image service must not have settings of {foreign}.");
        }

        builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.AddServerHeader = false;
            kestrel.Limits.MaxRequestBodySize = ImageProtocol.LargestUpload;
        });
        builder.Services.AddSingleton(DecoderSettings.Default).AddSingleton<ImageDecoder>();

        var app = builder.Build();
        app.MapPost(ImageProtocol.Path + "{task}", PrepareAsync);
        app.MapGet("/health", async (ImageDecoder decoder, CancellationToken cancellationToken) =>
            Results.StatusCode(await decoder.IsWorkingAsync(cancellationToken)
                ? StatusCodes.Status200OK
                : StatusCodes.Status503ServiceUnavailable));
        return app;
    }

    private static async Task<IResult> PrepareAsync(
        string task, HttpRequest request, ImageDecoder decoder, CancellationToken cancellationToken)
    {
        if (!ImageProtocol.Tasks.Values.Contains(task))
        {
            return Results.NotFound();
        }

        var result = await decoder.RunAsync(task, request.Body, cancellationToken);
        return result.State switch
        {
            DecodingState.Done => Results.Bytes(result.Answer),
            DecodingState.WrongType => Refuse(ImageProtocol.WrongType),
            DecodingState.TooManyPixels => Refuse(ImageProtocol.TooManyPixels),
            DecodingState.TooLarge => Refuse(ImageProtocol.TooLarge),
            DecodingState.Busy => Refuse(ImageProtocol.Busy, StatusCodes.Status503ServiceUnavailable),
            _ => Results.StatusCode(StatusCodes.Status500InternalServerError),
        };
    }

    private static IResult Refuse(string reason, int status = StatusCodes.Status422UnprocessableEntity) =>
        Results.Text(reason, statusCode: status);
}
