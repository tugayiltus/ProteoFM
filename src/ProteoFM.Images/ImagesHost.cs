using Microsoft.AspNetCore.Connections;

namespace ProteoFM.Images;

/// <summary>
/// Composes the image service. It knows no organization, no person and no file name, and it needs no setting.
/// </summary>
public static class ImagesHost
{
    // A broken image could take over this process. What it does not have cannot be taken.
    private static readonly string[] ForeignSettings = ["Database", "DataProtection", "Mail", "Storage"];

    /// <param name="args">Only where to listen. Everything else is fixed.</param>
    /// <param name="decoder">How an image is decoded. Nothing means as in an installation.</param>
    /// <param name="lifetime">What ends the service. Nothing means the usual signals.</param>
    /// <exception cref="InvalidOperationException">The process was given access to something it must not reach.</exception>
    public static WebApplication Build(
        string[] args, DecoderSettings? decoder = null, IHostLifetime? lifetime = null)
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
        builder.Services.AddSingleton<IMemoryPoolFactory<byte>, ClearedMemory>()
            .AddSingleton(decoder ?? DecoderSettings.Default).AddSingleton<ImageDecoder>();
        if (lifetime is not null)
        {
            builder.Services.AddSingleton(lifetime);
        }

        var app = builder.Build();
        app.MapPost(ImageProtocol.Path + "{task}", PrepareAsync);
        app.MapGet("/health", async (ImageDecoder decoder, CancellationToken cancellationToken) =>
            Results.StatusCode(await decoder.IsWorkingAsync(cancellationToken)
                ? StatusCodes.Status200OK
                : StatusCodes.Status503ServiceUnavailable));
        return app;
    }

    private static async Task PrepareAsync(string task, HttpContext context, ImageDecoder decoder)
    {
        var response = context.Response;
        if (task != ImageProtocol.PrintTask && !ImageProtocol.Tasks.Values.Contains(task))
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var result = await decoder.RunAsync(task, context.Request.Body, context.RequestAborted);
        try
        {
            await (result.State switch
            {
                DecodingState.Done => SendAsync(response, result.Answer),
                DecodingState.WrongType => RefuseAsync(response, ImageProtocol.WrongType),
                DecodingState.TooManyPixels => RefuseAsync(response, ImageProtocol.TooManyPixels),
                DecodingState.TooLarge => RefuseAsync(response, ImageProtocol.TooLarge),
                DecodingState.Busy => RefuseAsync(response, ImageProtocol.Busy, StatusCodes.Status503ServiceUnavailable),
                _ => RefuseAsync(response, ImageProtocol.Failed, StatusCodes.Status500InternalServerError),
            });
        }
        finally
        {
            result.Answer.Span.Clear();
        }
    }

    private static async Task SendAsync(HttpResponse response, Memory<byte> answer)
    {
        response.ContentLength = answer.Length;
        await response.Body.WriteAsync(answer, response.HttpContext.RequestAborted);
    }

    private static Task RefuseAsync(
        HttpResponse response, string reason, int status = StatusCodes.Status422UnprocessableEntity)
    {
        response.StatusCode = status;
        return response.WriteAsync(reason, response.HttpContext.RequestAborted);
    }
}
