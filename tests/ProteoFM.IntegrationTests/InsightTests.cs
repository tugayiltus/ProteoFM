using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;

namespace ProteoFM.IntegrationTests;

/// <summary>What the server says about data, what a model may add to it, and how a person makes a note of it.</summary>
[Collection(nameof(RunsAlone))]
public sealed class InsightTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : InsightTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    [Fact]
    public async Task TheFactsOfAMeasurementAreValuesAndTheExplanationsStandApart()
    {
        await AllowAsync();
        var run = await ReadRunAsync(await ExplainAsync(OfMeter(await MeasuredAsync())));

        Assert.Equal("Done", TextOf(run, "state"));
        Assert.Equal(5, NumberOf(run, "count"));
        Assert.Equal(229, NumberOf(run, "lowest"));
        Assert.Equal(260, NumberOf(run, "highest"));
        Assert.Equal(236, NumberOf(run, "mean"));
        Assert.Equal(1, NumberOf(run, "crossed"));
        Assert.Equal(Guess, Assert.Single(run.GetProperty("explanations").EnumerateArray()).GetString());
        Assert.DoesNotContain(
            run.GetProperty("facts").EnumerateArray(),
            fact => TextOf(fact, "text")!.Contains(Guess, StringComparison.Ordinal));
        Assert.Equal("test-1", TextOf(run, "model"));
    }

    [Fact]
    public async Task ThePreviewIsExactlyWhatIsSentAndSendsNothingItself()
    {
        await AllowAsync();
        var order = OfMeter(await MeasuredAsync());
        var shown = await PreviewAsync(order);
        await DeliverAsync();
        Assert.Empty(Drafter.Calls);

        await ExplainAsync(order);

        Assert.Equal(TextOf(shown, "prompt"), Assert.Single(Drafter.Calls).Question.Text);
    }

    [Fact]
    public async Task TooFewValuesAreNotSentAndGiveNoEstimate()
    {
        await AllowAsync();
        var meter = await AddMeterAsync();
        await MeasureAsync(meter, 230, 231, 229, 232);

        var shown = await PreviewAsync(OfMeter(meter));
        var started = await TryStartAsync(OfMeter(meter));
        await DeliverAsync();

        Assert.False(shown.GetProperty("isEnough").GetBoolean());
        Assert.Equal(TooLittle, started.Refusal);
        Assert.Empty(Drafter.Calls);
        Assert.Equal(0L, await CountAsync(Runs));
    }

    [Theory]
    [InlineData("The voltage will reach 275 V tomorrow.")]
    [InlineData("It rose by 12.5 %.")]
    public async Task ANumberThatIsNoFactMakesTheTextBeRefused(string text)
    {
        await AllowAsync();
        Drafter.Answer = _ => Explaining(Guess, text);

        var id = await ExplainAsync(OfMeter(await MeasuredAsync()));

        var run = await ReadRunAsync(id);
        Assert.Equal(("Refused", "UnknownNumber"), (TextOf(run, "state"), TextOf(run, "refusal")));
        Assert.Empty(run.GetProperty("explanations").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, run.GetProperty("text").ValueKind);
        Assert.Equal(NoDraft, (await AcceptAsync(id)).Refusal);
    }

    /// <summary>With 12 of 14 answered the two missing questions stay missing, whatever the model says about them.</summary>
    [Fact]
    public async Task TwoOfFourteenQuestionsStayWithoutAnAnswer()
    {
        await AllowAsync();
        var (inspection, _) = await InspectedAsync(questions: 14, answered: 12);
        Drafter.Answer = _ => new DraftAnswer(
            [
                new DraftedField("explanation", "Question M and Question N were both answered with yes.", 0.9),
                new DraftedField("answer", "yes", 0.9),
            ], []);

        var id = await ExplainAsync(OfInspection(inspection));
        var run = await ReadRunAsync(id);

        Assert.Equal((14m, 12m, 2m), (NumberOf(run, "questions"), NumberOf(run, "answered"), NumberOf(run, "unanswered")));
        Assert.Equal(["Question M", "Question N"], OpenOf(run));
        Assert.Contains("Without an answer: Question M", Assert.Single(Drafter.Calls).Question.Text, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(id)).Status);
        var note = await OnlyNoteAsync("inspectionId", inspection);
        Assert.Equal(["Question M", "Question N"], OpenOf(note));
        var answers = (await Planner.Client.ReadAsync($"inspections/{inspection}")).GetProperty("answers");
        Assert.Equal(12, answers.GetArrayLength());
    }

    [Fact]
    public async Task AReportIsExplainedByItsOwnTotal()
    {
        await AllowAsync();
        for (var number = 0; number < 3; number++)
        {
            await CreateWorkAsync();
        }

        var run = await ReadRunAsync(await ExplainAsync(new { kind = "Report", reportId = "R01" }));

        Assert.Equal((3m, 3m), (NumberOf(run, "rows"), NumberOf(run, "total")));
        Assert.DoesNotContain("Pump leaks", Assert.Single(Drafter.Calls).Question.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingIsMadeUntilAPersonAcceptsTheEditedText()
    {
        await AllowAsync();
        var meter = await MeasuredAsync();
        var works = await CountAsync(Works);
        var id = await ExplainAsync(OfMeter(meter));
        Assert.Empty(await NotesAsync("meterId", meter));

        var edited = await Planner.Client.PutAsync(
            $"{Insights}/{id}", new { version = await RunVersionAsync(id), text = "The filter was changed late." });
        Assert.Equal(HttpStatusCode.OK, edited.Status);
        var accepted = await AcceptAsync(id);

        Assert.Equal((HttpStatusCode.OK, "Accepted"), (accepted.Status, TextOf(accepted.Body, "decision")));
        var note = await OnlyNoteAsync("meterId", meter);
        Assert.Equal("The filter was changed late.", TextOf(note, "text"));
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task TwoAcceptancesAtOnceMakeOneNote()
    {
        await AllowAsync();
        var meter = await MeasuredAsync();
        var id = await ExplainAsync(OfMeter(meter));
        var version = await RunVersionAsync(id);

        var answers = await Task.WhenAll(AcceptAsync(id, version), AcceptAsync(id, version));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Conflict);
        await OnlyNoteAsync("meterId", meter);
    }

    [Fact]
    public async Task ARejectionKeepsItsReasonAndIsTheLastWord()
    {
        await AllowAsync();
        var meter = await MeasuredAsync();
        var id = await ExplainAsync(OfMeter(meter));
        var path = $"{Insights}/{id}/reject";
        var version = await RunVersionAsync(id);

        Assert.Equal(
            HttpStatusCode.BadRequest, (await Planner.Client.PostAsync(path, new { version, reason = " " })).Status);
        Assert.Equal(
            HttpStatusCode.OK, (await Planner.Client.PostAsync(path, new { version, reason = "Not plausible." })).Status);

        var run = await ReadRunAsync(id);
        Assert.Equal(("Rejected", "Not plausible."), (TextOf(run, "decision"), TextOf(run, "reason")));
        Assert.Equal(IsDecided, (await AcceptAsync(id)).Refusal);
        Assert.Empty(await NotesAsync("meterId", meter));
    }

    [Fact]
    public async Task ASourceThatChangedRefusesTheAcceptanceButNotTheRejection()
    {
        await AllowAsync();
        var (inspection, fields) = await InspectedAsync(questions: 4, answered: 3);
        var id = await ExplainAsync(OfInspection(inspection));
        await AnswerAsync(inspection, fields[3]);

        Assert.Equal(Changed409, (await AcceptAsync(id)).Refusal);
        var rejected = await Planner.Client.PostAsync(
            $"{Insights}/{id}/reject", new { version = await RunVersionAsync(id), reason = "Out of date." });

        Assert.Equal(HttpStatusCode.OK, rejected.Status);
    }

    [Fact]
    public async Task ARunIsStartedOnlyForTheDataThatWasShown()
    {
        await AllowAsync();
        var meter = await MeasuredAsync();
        var digest = TextOf(await PreviewAsync(OfMeter(meter)), "digest");
        await MeasureAsync(meter, 233);

        var started = await Planner.Client.PostAsync(Insights, new { order = OfMeter(meter), digest });

        Assert.Equal(Changed409, started.Refusal);
    }

    [Theory]
    [InlineData("meterId", "Inspection")]
    [InlineData("inspectionId", "Measurement")]
    public async Task TheSourceHasToFitTheKind(string field, string kind)
    {
        await AllowAsync();
        var order = new Dictionary<string, object> { ["kind"] = kind, [field] = Guid.NewGuid() };

        Assert.Equal(HttpStatusCode.BadRequest, (await Planner.Client.PostAsync($"{Insights}/preview", order)).Status);
    }

    private async Task<IReadOnlyList<JsonElement>> NotesAsync(string field, Guid id) =>
        [.. (await Planner.Client.ReadAsync($"{Insights}/notes?{field}={id}")).EnumerateArray()];

    private async Task<JsonElement> OnlyNoteAsync(string field, Guid id) => Assert.Single(await NotesAsync(field, id));
}
