using Microsoft.AspNetCore.Builder;
using ProteoFM.Images;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>The image service itself, on a port of this machine. It decodes in processes of its own, as always.</summary>
public sealed class ImageServer : IAsyncDisposable
{
    public const string UrlSetting = "Images:Url";
    private readonly WebApplication app;

    private ImageServer(WebApplication app) => this.app = app;

    /// <summary>For an API that prepares no images. Nothing listens there.</summary>
    public static IReadOnlyDictionary<string, string?> Unreachable { get; } = new Dictionary<string, string?>
    {
        [UrlSetting] = "http://127.0.0.1:9",
    };

    public string Address => app.Urls.Single();

    public static async Task<ImageServer> StartAsync()
    {
        var app = ImagesHost.Build(["--urls=http://127.0.0.1:0"]);
        await app.StartAsync();
        return new ImageServer(app);
    }

    public ValueTask DisposeAsync() => app.DisposeAsync();
}
