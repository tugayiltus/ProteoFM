using System.Net;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Sends another content without saying how long it is.</summary>
public sealed class UnannouncedContent : HttpContent
{
    private readonly HttpContent content;

    public UnannouncedContent(HttpContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        this.content = content;
        Headers.ContentType = content.Headers.ContentType;
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        content.CopyToAsync(stream, context);

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            content.Dispose();
        }

        base.Dispose(disposing);
    }
}
