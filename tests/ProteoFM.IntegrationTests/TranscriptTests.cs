using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>A01: a request that is spoken, corrected and sent once.</summary>
[Collection(nameof(RunsAlone))]
public sealed class TranscriptTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : RecordingTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    private const string Spoken = "Water leaks under the sink of the kitchen.";

    [Fact]
    public async Task AVoiceBecomesWordsThatThePersonCorrectsAndSends()
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var id = await SpokenAsync(requester);

        await DeliverAsync();

        var heard = await TranscriptAsync(requester, id);
        Assert.Equal(("Done", Heard, Heard), (TextOf(heard, "state"), TextOf(heard, "machineText"), TextOf(heard, "text")));
        var call = Assert.Single(Transcriber.Calls);
        Assert.Equal(("en", "audio/ogg"), (call.Language, call.ContentType));
        Assert.Equal(TestImages.Sound, call.Sound.ToArray());
        var file = heard.GetProperty("file").GetProperty("id").GetGuid();
        Assert.Equal(TestImages.Sound, await requester.ReadBytesAsync($"files/{file}/content"));

        var corrected = await CorrectAsync(requester, id, Spoken);
        Assert.Equal(HttpStatusCode.OK, corrected.Status);
        Assert.Equal((Heard, Spoken), (TextOf(corrected.Body, "machineText"), TextOf(corrected.Body, "text")));

        var sent = await ConfirmAsync(requester, id, corrected.Version);

        Assert.Equal(HttpStatusCode.Created, sent.Status);
        Assert.Equal(Spoken, TextOf(sent.Body, "description"));
        Assert.Equal(sent.Id, (await TranscriptAsync(requester, id)).GetProperty("requestId").GetGuid());
    }

    [Fact]
    public async Task AConfirmedTextMakesOneRequestOnly()
    {
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var id = await SpokenAsync(requester);
        var version = (await CorrectAsync(requester, id, Spoken)).Version;
        Assert.Equal(OldVersion, (await ConfirmAsync(requester, id, version - 1)).Refusal);

        var answers = await Task.WhenAll(ConfirmAsync(requester, id, version), ConfirmAsync(requester, id, version));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(Confirmed, Assert.Single(answers, answer => answer.Status != HttpStatusCode.Created).Refusal);
        Assert.Equal(Confirmed, (await ConfirmAsync(requester, id, version + 1)).Refusal);
        Assert.Equal(Confirmed, (await CorrectAsync(requester, id, "Something else.")).Refusal);
        Assert.Equal(Confirmed, (await requester.DeleteAsync($"{Transcripts}/{id}")).Refusal);
        Assert.Equal(1L, await CountAsync("org.work_orders"));
    }

    [Fact]
    public async Task ARequestThatIsRefusedLeavesTheDraft()
    {
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var id = await SpokenAsync(requester);
        var version = (await CorrectAsync(requester, id, Spoken)).Version;

        Assert.Equal(HttpStatusCode.BadRequest, (await ConfirmAsync(requester, id, version, " ")).Status);

        var draft = await TranscriptAsync(requester, id);
        Assert.Equal((Spoken, version), (TextOf(draft, "text"), draft.GetProperty("version").GetInt32()));
        Assert.Equal(HttpStatusCode.Created, (await ConfirmAsync(requester, id, version)).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ABrokenOrSlowServerLosesNothing(bool isSlow)
    {
        await TurnOnAsync();
        Transcriber.Answer = () => throw (isSlow ? new TaskCanceledException() : new HttpRequestException("Broken."));
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var id = await SpokenAsync(requester);

        await DeliverAsync();
        Assert.Equal("Waiting", TextOf(await TranscriptAsync(requester, id), "state"));
        Assert.Equal(HttpStatusCode.OK, (await CorrectAsync(requester, id, Spoken)).Status);
        await DeliverAsync(rounds: 4);

        Assert.Equal(3, Transcriber.Calls.Count);
        var draft = await TranscriptAsync(requester, id);
        Assert.Equal(("Failed", Spoken), (TextOf(draft, "state"), TextOf(draft, "text")));
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("machineText").ValueKind);
        var file = draft.GetProperty("file").GetProperty("id").GetGuid();
        Assert.Equal(TestImages.Sound, await requester.ReadBytesAsync($"files/{file}/content"));
        Assert.Equal(
            HttpStatusCode.Created, (await ConfirmAsync(requester, id, draft.GetProperty("version").GetInt32())).Status);
    }

    [Theory]
    [InlineData(true, "Done", 1)]
    [InlineData(false, "Failed", 0)]
    public async Task ASlowVirusScanIsNoFailedCallOfTheServer(bool endsInTime, string state, int calls)
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var made = await SpeakAsync(requester);
        Assert.Equal(HttpStatusCode.Created, made.Status);

        await DeliverAsync(rounds: OutboxProcessor.MaxAttempts - 1);
        Assert.Equal("Waiting", TextOf(await TranscriptAsync(requester, made.Id), "state"));
        Assert.Empty(Transcriber.Calls);
        if (endsInTime)
        {
            await SetScanAsync("Clean");
        }

        await DeliverAsync();

        Assert.Equal(state, TextOf(await TranscriptAsync(requester, made.Id), "state"));
        Assert.Equal(calls, Transcriber.Calls.Count);
    }

    [Fact]
    public async Task WordsThatThePersonWroteStayWhenTheServerAnswersLater()
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var id = await SpokenAsync(requester);
        var version = 0;
        Transcriber.Meanwhile = async () => version = (await CorrectAsync(requester, id, Spoken)).Version;

        await DeliverAsync();

        var draft = await TranscriptAsync(requester, id);
        Assert.Equal((Heard, Spoken), (TextOf(draft, "machineText"), TextOf(draft, "text")));
        Assert.Equal(version, draft.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task WithoutTheDecisionOfTheOrganizationNothingLeaves()
    {
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var id = await SpokenAsync(requester);

        await DeliverAsync();

        Assert.Equal("Off", TextOf(await TranscriptAsync(requester, id), "state"));
        Assert.Empty(Transcriber.Calls);
        Assert.Equal(HttpStatusCode.Created, (await ConfirmAsync(requester, id, version: 1)).Status);
    }

    [Fact]
    public async Task AServerThatIsTurnedOffMeanwhileGetsAndGivesNothing()
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var before = await SpokenAsync(requester);
        await TurnOnAsync(("transcription", Server(isOn: false)));
        await DeliverAsync();
        Assert.Equal("Off", TextOf(await TranscriptAsync(requester, before), "state"));
        Assert.Empty(Transcriber.Calls);

        await TurnOnAsync();
        var during = await SpokenAsync(requester);
        Transcriber.Meanwhile = () => TurnOnAsync(("transcription", Server(isOn: false)));
        await DeliverAsync();

        var draft = await TranscriptAsync(requester, during);
        Assert.Equal("Off", TextOf(draft, "state"));
        Assert.Equal(JsonValueKind.Null, draft.GetProperty("machineText").ValueKind);
    }

    [Fact]
    public async Task ASensitiveOrUnknownCategoryNeedsItsOwnDecision()
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var unknown = await SpeakAsync(requester, "&language=en", "audio/ogg", TestImages.Sound);
        Assert.Equal("Withheld", TextOf(unknown.Body, "state"));

        // It becomes sensitive after the recording came in.
        var waiting = await SpokenAsync(requester);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, await CreateTeamAsync())).Status);
        await DeliverAsync();
        Assert.Equal("Withheld", TextOf(await TranscriptAsync(requester, waiting), "state"));
        Assert.Equal("Withheld", TextOf((await SpeakAsync(requester)).Body, "state"));
        Assert.Empty(Transcriber.Calls);

        await TurnOnAsync(("sendsSensitive", true));
        var allowed = await SpokenAsync(requester);
        await DeliverAsync();
        Assert.Equal("Done", TextOf(await TranscriptAsync(requester, allowed), "state"));
        Assert.Single(Transcriber.Calls);
    }

    [Fact]
    public async Task AHarmfulRecordingIsNeverSent()
    {
        await TurnOnAsync();
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var id = (await SpeakAsync(requester)).Id;
        await DeliverAsync();
        Assert.Equal("Waiting", TextOf(await TranscriptAsync(requester, id), "state"));

        await SetScanAsync("Refused");
        await DeliverAsync();

        Assert.Equal("Failed", TextOf(await TranscriptAsync(requester, id), "state"));
        Assert.Empty(Transcriber.Calls);
    }

    [Fact]
    public async Task OnlyThePersonReadsADraftAndLaterWhoSeesTheRequest()
    {
        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        var other = (await SignInAsync("other", Role.Requester)).Client;
        var id = await SpokenAsync(requester);
        var file = (await TranscriptAsync(requester, id)).GetProperty("file").GetProperty("id").GetGuid();
        foreach (var stranger in new[] { Admin, other })
        {
            Assert.Equal(NotFound, (await stranger.GetAsync($"{Transcripts}/{id}")).Refusal);
            Assert.Equal(NotFound, (await stranger.GetAsync($"files/{file}/content")).Refusal);
            Assert.Equal(NotFound, (await stranger.PutAsync($"{Transcripts}/{id}", new { text = "Mine.", version = 1 })).Refusal);
            Assert.Equal(NotFound, (await stranger.DeleteAsync($"{Transcripts}/{id}")).Refusal);
            Assert.Equal(NotFound, (await ConfirmAsync(stranger, id, version: 1)).Refusal);
        }

        var request = (await ConfirmAsync(requester, id, version: 1)).Id;

        Assert.Equal(id, (await Admin.ReadAsync($"work-orders/{request}/transcript")).GetProperty("id").GetGuid());
        Assert.Equal(TestImages.Sound, await Admin.ReadBytesAsync($"files/{file}/content"));
        Assert.Equal(NotFound, (await other.GetAsync($"{Transcripts}/{id}")).Refusal);
        Assert.Equal(NotFound, (await other.GetAsync($"work-orders/{request}/transcript")).Refusal);
        Assert.Equal(NotFound, (await other.GetAsync($"files/{file}/content")).Refusal);
    }

    [Fact]
    public async Task AnotherOrganizationKnowsNothingOfIt()
    {
        var id = await SpokenAsync(Admin);
        var foreign = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(foreign), foreign);

        Assert.Equal(NotFound, (await stranger.GetAsync($"{Transcripts}/{id}")).Refusal);
        Assert.Equal(NotFound, (await stranger.DeleteAsync($"{Transcripts}/{id}")).Refusal);
        Assert.Contains("categoryId", (await SpeakAsync(stranger)).Fields);
    }

    [Fact]
    public async Task OnlyASoundInAKnownLanguageIsARecording()
    {
        var wrongType = (HttpStatusCode.BadRequest, "file.type");
        Assert.Equal(wrongType, (await SpeakAsync(Admin, "&language=en", "image/jpeg", TestImages.Photo())).Refusal);
        Assert.Equal(wrongType, (await SpeakAsync(Admin, "&language=en", "application/pdf", TestImages.Pdf)).Refusal);
        Assert.Contains("language", (await SpeakAsync(Admin, "&language=xx", "audio/ogg", TestImages.Sound)).Fields);
        Assert.Contains("language", (await SpeakAsync(Admin, "", "audio/ogg", TestImages.Sound)).Fields);
        Assert.Equal(0L, await CountAsync("org.files"));
    }

    [Fact]
    public async Task ARepeatedUploadKeepsOneRecordingAndTheTenthIsTheLast()
    {
        var first = await SpeakAsync(Admin, "same-key");
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), (await SpeakAsync(Admin, "same-key")).Refusal);
        for (var count = 1; count < 10; count++)
        {
            Assert.Equal(HttpStatusCode.Created, (await SpeakAsync(Admin)).Status);
        }

        Assert.Equal((HttpStatusCode.Conflict, "transcript.limit"), (await SpeakAsync(Admin)).Refusal);
        Assert.Equal(10L, await CountAsync("org.transcripts"));

        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Transcripts}/{first.Id}")).Status);
        Assert.Equal((9L, 9L), (await CountAsync("org.transcripts"), await CountAsync("org.files")));
        Assert.Equal(HttpStatusCode.Created, (await SpeakAsync(Admin)).Status);
    }
}
