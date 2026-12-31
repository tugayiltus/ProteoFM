using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Translations;

namespace ProteoFM.UnitTests;

public sealed class LibreTranslateProviderTests
{
    private static readonly string[] Both = ["Pump [0] leaks.", "Now."];

    [Fact]
    public async Task ItSpeaksThePublicContract()
    {
        using var server = new Server(HttpStatusCode.OK, """{"translatedText":["La pompe [0] coule déjà.","Voilà."]}""");

        var texts = await new LibreTranslateProvider(server).TranslateAsync(
            new TranslationCall(new Uri("https://translate.example.test/base/"), "a-key", "en", "fr", Both), Token);

        Assert.Equal(["La pompe [0] coule déjà.", "Voilà."], texts);
        Assert.Equal("POST https://translate.example.test/base/translate", server.Asked);
        using var body = JsonDocument.Parse(server.Body);
        Assert.Equal(Both, body.RootElement.GetProperty("q").EnumerateArray().Select(text => text.GetString()));
        Assert.Equal(
            ("en", "fr", "text", "a-key"),
            (Text(body, "source"), Text(body, "target"), Text(body, "format"), Text(body, "api_key")));
    }

    [Fact]
    public async Task WithoutAKeyItSendsNone()
    {
        using var server = new Server(HttpStatusCode.OK, """{"translatedText":["a","b"]}""");

        await AskAsync(server);

        Assert.DoesNotContain("api_key", server.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"translatedText":["one"]}""")]
    [InlineData(HttpStatusCode.OK, """{"translatedText":["one"," "]}""")]
    [InlineData(HttpStatusCode.OK, """{"translatedText":"one"}""")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":"Slowdown"}""")]
    [InlineData(HttpStatusCode.Found, "")]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":"Pump leaks"}""")]
    public async Task AnUnusableAnswerIsAFailureWithoutItsText(HttpStatusCode status, string body)
    {
        using var server = new Server(status, body);

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => AskAsync(server));

        Assert.DoesNotContain("Pump", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheWorkerReachesNoHostThatTheOperatorDidNotApprove()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddLogging().AddOutboxProcessing().BuildServiceProvider();
        var provider = Assert.Single(services.GetServices<ITranslationProvider>());

        await Assert.ThrowsAsync<DestinationNotApprovedException>(() => provider.TranslateAsync(
            new TranslationCall(new Uri("https://translate.example.test"), null, "en", "fr", Both), Token));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<IReadOnlyList<string>> AskAsync(Server server) => new LibreTranslateProvider(server).TranslateAsync(
        new TranslationCall(new Uri("https://translate.example.test"), null, "en", "fr", Both), Token);

    private static string? Text(JsonDocument body, string name) => body.RootElement.GetProperty(name).GetString();

    private sealed class Server(HttpStatusCode status, string answer) : HttpMessageHandler, IHttpClientFactory
    {
        public string Asked { get; private set; } = string.Empty;

        public string Body { get; private set; } = string.Empty;

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = $"{request.Method} {request.RequestUri}";
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(answer, Encoding.UTF8, "application/json"),
            };
        }
    }
}
