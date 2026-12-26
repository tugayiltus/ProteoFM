using System.Buffers.Binary;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Stands where the image service belongs and answers whatever a test wants.</summary>
public sealed class FakeImageService : IAsyncDisposable
{
    private const int LengthSize = 4;
    private readonly WebApplication app;
    private int calls;

    private FakeImageService(WebApplication app) => this.app = app;

    /// <summary>How many images came here.</summary>
    public int Calls => Volatile.Read(ref calls);

    /// <summary>What happens with an image. At first, every one becomes the same small photo.</summary>
    public Func<HttpContext, Task> Answer { get; set; } = context => SendAsync(context, Good());

    public Dictionary<string, string?> Settings => new() { [ImageServer.UrlSetting] = app.Urls.Single() };

    public static async Task<FakeImageService> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder(["--urls=http://127.0.0.1:0"]);
        builder.Logging.ClearProviders();
        var service = new FakeImageService(builder.Build());
        service.app.Run(async context =>
        {
            await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            Interlocked.Increment(ref service.calls);
            await service.Answer(context);
        });
        await service.app.StartAsync();
        return service;
    }

    /// <summary>An answer in the form that the real service has.</summary>
    public static byte[] Good() => Join(
        TestImages.Create(20, 10, SKEncodedImageFormat.Jpeg), TestImages.Create(20, 10, SKEncodedImageFormat.Webp));

    public static byte[] Join(byte[] image, byte[] preview, int? length = null)
    {
        var start = new byte[LengthSize];
        BinaryPrimitives.WriteInt32BigEndian(start, length ?? image.Length);
        return [.. start, .. image, .. preview];
    }

    public static Task SendAsync(HttpContext context, byte[] answer)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Response.Body.WriteAsync(answer, context.RequestAborted).AsTask();
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();
}
