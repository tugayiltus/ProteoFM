using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.Modules;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity.Federation;

namespace ProteoFM.UnitTests;

/// <summary>The contract of ADR-0080 against a server that lives in the test. No real server was tried.</summary>
public sealed class AssistanceProviderTests
{
    private static readonly Uri Address = new("https://assistant.example.test/base/");
    private static readonly byte[] Sound = [1, 2, 3];
    private static readonly DraftQuestion Question = new(
        "en", "Water under the sink", null, [new DraftOption(Guid.Parse("11111111-1111-1111-1111-111111111111"), "Repair")],
        [], [], []);

    private static readonly DraftQuestion StepQuestion = new("en", "Service manual", null, [], [], [], [])
    {
        Purpose = "manual_steps",
        Document = new DraftDocument("application/pdf", "JVBERg==", "Pumpworks", "PX-200", "2.0", 40),
    };

    [Fact]
    public async Task ARecordingGoesOutAsItIsAndComesBackAsText()
    {
        using var server = new Server(HttpStatusCode.OK, """{"text":" Water under the sink "}""");

        var text = await new HttpTranscriptionProvider(server).TranscribeAsync(
            new TranscriptionCall(Address, "a-key", "en", "audio/mp4", Sound), Token);

        Assert.Equal("Water under the sink", text);
        Assert.Equal("POST https://assistant.example.test/base/transcribe?language=en", server.Asked);
        Assert.Equal(("audio/mp4", "Bearer a-key"), (server.ContentType, server.Authorization));
        Assert.Equal(Sound, server.Body);
    }

    [Fact]
    public async Task WithoutAKeyNoneGoesOut()
    {
        using var server = new Server(HttpStatusCode.OK, """{"text":"Water"}""");

        await TranscribeAsync(server);

        Assert.Null(server.Authorization);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"text":" "}""")]
    [InlineData(HttpStatusCode.OK, """{"text":"a\u0000b"}""")]
    [InlineData(HttpStatusCode.OK, """{"text":["Water"]}""")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "null")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.Found, "")]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":"Water"}""")]
    public async Task AnUnusableTranscriptIsAFailureWithoutItsText(HttpStatusCode status, string body)
    {
        using var server = new Server(status, body);

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => TranscribeAsync(server));

        Assert.DoesNotContain("Water", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATranscriptThatNoRequestCanHoldIsAFailure()
    {
        using var server = new Server(HttpStatusCode.OK, JsonSerializer.Serialize(new { text = new string('a', 4001) }));

        await Assert.ThrowsAsync<HttpRequestException>(() => TranscribeAsync(server));
    }

    [Fact]
    public async Task AQuestionAndItsDraftAreJson()
    {
        using var server = new Server(
            HttpStatusCode.OK,
            """{"fields":[{"name":"title","value":"Leak","confidence":0.8}],"grounds":["22222222-2222-2222-2222-222222222222"]}""");

        var answer = await new HttpDraftProvider(server).DraftAsync(new DraftCall(Address, "a-key", Question), Token);

        Assert.Equal(new DraftedField("title", "Leak", 0.8), Assert.Single(answer.Fields!));
        Assert.Equal(Guid.Parse("22222222-2222-2222-2222-222222222222"), Assert.Single(answer.Grounds!));
        Assert.Equal("POST https://assistant.example.test/base/draft", server.Asked);
        Assert.Equal("Bearer a-key", server.Authorization);
        using var body = JsonDocument.Parse(server.Body);
        Assert.Equal("Water under the sink", body.RootElement.GetProperty("text").GetString());
        Assert.Equal("Repair", body.RootElement.GetProperty("workTypes")[0].GetProperty("name").GetString());
        Assert.DoesNotContain("a-key", body.RootElement.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"fields":"Leak"}""")]
    [InlineData(HttpStatusCode.OK, """{"fields":[],"grounds":["none"]}""")]
    [InlineData(HttpStatusCode.OK, "I cannot help with the leak.")]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    public async Task AnUnusableDraftIsAFailure(HttpStatusCode status, string body)
    {
        using var server = new Server(status, body);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => new HttpDraftProvider(server).DraftAsync(new DraftCall(Address, null, Question), Token));
    }

    [Fact]
    public async Task AManualGoesOutAsADocumentAndComesBackAsSteps()
    {
        using var server = new Server(
            HttpStatusCode.OK, """{"steps":[{"label":"Check the seal","page":3,"quote":"Check the seal."},{"label":"Go"}]}""");

        var answer = await new HttpDraftProvider(server).DraftAsync(new DraftCall(Address, null, StepQuestion), Token);

        Assert.Equal([new DraftedStep("Check the seal", null, 3, "Check the seal."), new("Go", null, null, null)], answer.Steps!);
        Assert.Equal("POST https://assistant.example.test/base/draft", server.Asked);
        using var body = JsonDocument.Parse(server.Body);
        Assert.Equal("manual_steps", body.RootElement.GetProperty("purpose").GetString());
        var document = body.RootElement.GetProperty("document");
        Assert.Equal("application/pdf", document.GetProperty("contentType").GetString());
        Assert.Equal("PX-200", document.GetProperty("model").GetString());
        Assert.Equal("2.0", document.GetProperty("edition").GetString());
    }

    [Theory]
    [InlineData("""{"fields":[],"grounds":[]}""")]
    [InlineData("""{"steps":[{"label":"Go","page":"three","quote":"Go."}]}""")]
    public async Task AnAnswerWithoutReadableStepsIsAFailure(string answer)
    {
        using var server = new Server(HttpStatusCode.OK, answer);

        await Assert.ThrowsAsync<HttpRequestException>(
            () => new HttpDraftProvider(server).DraftAsync(new DraftCall(Address, null, StepQuestion), Token));
    }

    /// <summary>A server that knows nothing of manuals gets the same question as before.</summary>
    [Fact]
    public async Task ADraftOfWorkNamesNoPurposeAndNoDocument()
    {
        using var server = new Server(HttpStatusCode.OK, """{"fields":[],"grounds":[]}""");

        await new HttpDraftProvider(server).DraftAsync(new DraftCall(Address, null, Question), Token);

        using var body = JsonDocument.Parse(server.Body);
        Assert.False(body.RootElement.TryGetProperty("purpose", out _));
        Assert.False(body.RootElement.TryGetProperty("document", out _));
    }

    [Fact]
    public async Task TheWorkerReachesNoHostThatTheOperatorDidNotApprove()
    {
        await using var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddLogging().AddOutboxProcessing().BuildServiceProvider();

        await Assert.ThrowsAsync<DestinationNotApprovedException>(() => Assert
            .Single(services.GetServices<ITranscriptionProvider>())
            .TranscribeAsync(new TranscriptionCall(Address, null, "en", "audio/mp4", Sound), Token));
        await Assert.ThrowsAsync<DestinationNotApprovedException>(() => Assert
            .Single(services.GetServices<IDraftProvider>()).DraftAsync(new DraftCall(Address, null, Question), Token));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Task<string> TranscribeAsync(Server server) => new HttpTranscriptionProvider(server).TranscribeAsync(
        new TranscriptionCall(Address, null, "en", "audio/mp4", Sound), Token);

    private sealed class Server(HttpStatusCode status, string answer) : HttpMessageHandler, IHttpClientFactory
    {
        public string Asked { get; private set; } = string.Empty;

        public string? Authorization { get; private set; }

        public string? ContentType { get; private set; }

        public byte[] Body { get; private set; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked = $"{request.Method} {request.RequestUri}";
            Authorization = request.Headers.Authorization?.ToString();
            ContentType = request.Content!.Headers.ContentType?.MediaType;
            Body = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(answer, Encoding.UTF8, "application/json"),
            };
        }
    }
}
