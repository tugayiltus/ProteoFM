using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

/// <summary>What the client accepts as the pixels of a picture. A decoder that was taken over can answer anything.</summary>
public sealed class PrintPixelsTests
{
    private static readonly byte[] Preview = [1, 2, 3];

    [Fact]
    public async Task ItGivesThePixelsThatFitTheSize()
    {
        var picture = await ReadAsync(HttpStatusCode.OK, [0, 0, 0, 2, 0, 0, 0, 1, 1, 2, 3, 4, 5, 6, 7, 8]);

        Assert.Equal((2, 1), (picture.Width, picture.Height));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], picture.Pixels.ToArray());
    }

    [Fact]
    public async Task ItRefusesASizeThatIsWrong()
    {
        foreach (var answer in new byte[][]
            {
                [],
                [0, 0, 0, 1],
                [0, 0, 0, 1, 0, 0, 0, 1],
                [0, 0, 0, 1, 0, 0, 0, 1, 1, 2, 3],
                [0, 0, 0, 1, 0, 0, 0, 1, 1, 2, 3, 4, 5],
                [0, 0, 0, 0, 0, 0, 0, 1, 1, 2, 3, 4],
                [255, 255, 255, 255, 255, 255, 255, 255, 1, 2, 3, 4],
                [0, 1, 0, 0, 0, 1, 0, 0, 1, 2, 3, 4],
                [0, 0, 1, 225, 0, 0, 0, 1, .. new byte[481 * 4]],
            })
        {
            Assert.Equal("images.unavailable", await RefusalAsync(HttpStatusCode.OK, answer));
        }
    }

    [Fact]
    public async Task ThePersonIsNotBlamedForAStoredPicture()
    {
        Assert.Equal("images.unavailable", await RefusalAsync(HttpStatusCode.UnprocessableEntity, [.. "type"u8]));
        Assert.Equal("images.unavailable", await RefusalAsync(HttpStatusCode.InternalServerError, [.. "failed"u8]));
        Assert.Equal("file.busy", await RefusalAsync(HttpStatusCode.ServiceUnavailable, [.. "busy"u8]));
    }

    private static async Task<string> RefusalAsync(HttpStatusCode status, byte[] answer)
    {
        var refusal = await Assert.ThrowsAsync<RejectedException>(() => ReadAsync(status, answer));
        Assert.Equal(RejectionKind.Unavailable, refusal.Kind);
        return refusal.Code;
    }

    private static async Task<PicturePixels> ReadAsync(HttpStatusCode status, byte[] answer)
    {
        using var handler = new FixedAnswer(status, answer);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://images.test") };
        var client = new ImageServiceClient(http, new ImageTurns(), NullLogger<ImageServiceClient>.Instance);
        return await client.ReadPixelsAsync(Preview, TestContext.Current.CancellationToken);
    }

    private sealed class FixedAnswer(HttpStatusCode status, byte[] answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/prepare/print", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new ByteArrayContent(answer) });
        }
    }
}
