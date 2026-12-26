using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>One answer at a time, and nobody loses one without a notice.</summary>
public sealed class InspectionAnswerTests(DatabaseFixture database) : InspectionTestBase(database)
{
    private static readonly string[] Pictures = ["image/jpeg"];

    private static readonly Guid Reading = new("00000200-0000-0000-0000-000000000003");
    private static readonly Guid Position = new("00000200-0000-0000-0000-000000000004");
    private static readonly Guid Photo = new("00000200-0000-0000-0000-000000000005");

    [Fact]
    public async Task TheServerSaysWhatIsStillMissing()
    {
        var id = await OfWorkAsync(await PublishedAsync());
        Assert.Equal("Missing", FaultOf(await Technician.Client.ReadAsync($"{Inspections}/{id}"), Seal));

        var saved = await AnswerAsync(id, YesNo(Seal, false), Seal);

        Assert.Null(FaultOf(saved.Body, Seal));
        var answer = AnswerOf(saved.Body, Seal);
        Assert.Equal(1, answer.GetProperty("version").GetInt32());
        Assert.False(answer.GetProperty("answer").GetProperty("value").GetBoolean());
        Assert.NotNull(TextOf(answer, "answeredByName"));
    }

    [Fact]
    public async Task TheSameRequestTwiceMakesOneAnswer()
    {
        var id = await OwnAsync(await PublishedAsync());

        Assert.Equal(HttpStatusCode.OK, (await AnswerAsync(Technician.Client, id, Seal, 0, YesNo(Seal, true))).Status);
        Assert.Equal(Outdated, (await AnswerAsync(Technician.Client, id, Seal, 0, YesNo(Seal, true))).Refusal);

        Assert.Equal(1L, await RevisionsAsync(id));
    }

    [Fact]
    public async Task TheSlowerPersonHearsOfIt()
    {
        var id = await OwnAsync(await PublishedAsync());

        var answers = await Task.WhenAll(
            AnswerAsync(Technician.Client, id, Seal, 0, YesNo(Seal, true)),
            AnswerAsync(Technician.Client, id, Seal, 0, YesNo(Seal, false)));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
        Assert.Equal(1L, await RevisionsAsync(id));
    }

    [Fact]
    public async Task DifferentFieldsNeverCollide()
    {
        var id = await OwnAsync(await PublishedAsync());

        var answers = await Task.WhenAll(
            AnswerAsync(Technician.Client, id, Seal, 0, YesNo(Seal, true)),
            AnswerAsync(Technician.Client, id, Noise, 0, YesNo(Noise, false)));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal(2L, await RevisionsAsync(id));
    }

    [Fact]
    public async Task EveryChangeStaysInTheHistory()
    {
        var id = await OwnAsync(await PublishedAsync());
        await AnswerAsync(id, YesNo(Seal, true), Seal);

        await AnswerAsync(Technician.Client, id, Seal, 1, YesNo(Seal, false));
        var cleared = await AnswerAsync(Technician.Client, id, Seal, 2, answer: null);

        Assert.Equal(3, AnswerOf(cleared.Body, Seal).GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, AnswerOf(cleared.Body, Seal).GetProperty("answer").ValueKind);
        Assert.Equal("Missing", FaultOf(cleared.Body, Seal));
        Assert.Equal(3L, await RevisionsAsync(id));
    }

    [Fact]
    public async Task AHiddenFieldKeepsNoAnswer()
    {
        var id = await OwnAsync(await PublishedWithAsync(
            Question(Seal),
            Question(Noise, visibleWhen: new { type = "boolean", fieldId = Seal, value = true })));
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "inspection.hidden_field"),
            (await AnswerAsync(Technician.Client, id, Noise, 0, YesNo(Noise, true))).Refusal);
        await AnswerAsync(id, YesNo(Seal, true), Seal);
        await AnswerAsync(id, YesNo(Noise, true), Noise);

        var hidden = await AnswerAsync(Technician.Client, id, Seal, 1, YesNo(Seal, false));

        Assert.Equal(JsonValueKind.Null, AnswerOf(hidden.Body, Noise).GetProperty("answer").ValueKind);
        Assert.False(FieldOf(hidden.Body, Noise).GetProperty("isVisible").GetBoolean());
    }

    [Fact]
    public async Task AWrongAnswerIsRefusedWithItsFault()
    {
        var id = await OwnAsync(await PublishedWithAsync(
            Question(Seal),
            new
            {
                type = "number",
                id = Reading,
                phase = "Work",
                label = "Pressure",
                unit = "bar",
                precision = 1,
                minimum = 0,
                maximum = 16,
            },
            new { type = "photo", id = Photo, phase = "Work", label = "Pump", contentTypes = Pictures, largestBytes = 1000 }));

        await AssertWrongAsync(id, Reading, new { type = "number", fieldId = Reading, value = 17 }, "OutsideLimits");
        await AssertWrongAsync(id, Reading, YesNo(Reading, true), "WrongType");
        await AssertWrongAsync(
            id, Photo,
            new { type = "file", fieldId = Photo, fileId = Guid.NewGuid(), contentType = "image/jpeg", bytes = 10 },
            "WrongType");
        await AssertWrongAsync(id, Seal, new { type = "notApplicable", fieldId = Seal, reason = "No seal." }, "WrongType");
        Assert.Equal(
            HttpStatusCode.BadRequest, (await AnswerAsync(Technician.Client, id, Seal, 0, YesNo(Noise, true))).Status);
        Assert.Equal(
            NotFound, (await AnswerAsync(Technician.Client, id, Guid.NewGuid(), 0, answer: null)).Refusal);
        Assert.Equal(0L, await RevisionsAsync(id));
    }

    [Fact]
    public async Task APositionComesOnlyFromThePersonAndHasAWayOut()
    {
        var id = await OwnAsync(await PublishedWithAsync(
            new { type = "place", id = Position, phase = "Work", label = "Where?", isRequired = true }));

        var declined = await AnswerAsync(
            id, new { type = "notApplicable", fieldId = Position, reason = "No signal." }, Position);
        Assert.Null(FaultOf(declined.Body, Position));
        var given = await AnswerAsync(
            Technician.Client, id, Position, 1,
            new { type = "place", fieldId = Position, latitude = 41.5, longitude = 29.25, accuracyMeters = 12.5 });

        Assert.Equal(12.5m, AnswerOf(given.Body, Position).GetProperty("answer").GetProperty("accuracyMeters").GetDecimal());
    }

    [Fact]
    public async Task OnlyThePersonOfTheInspectionAnswers()
    {
        var id = await OfWorkAsync(await PublishedAsync());

        Assert.Equal(Forbidden, (await AnswerAsync(Admin, id, Seal, 0, YesNo(Seal, true))).Refusal);
    }

    [Fact]
    public async Task NobodyAnswersBeforeTheStartOrWhileTheWorkRests()
    {
        var procedure = await PublishedAsync();
        var planned = (await BeginAsync(Admin, Alone(procedure, Technician.Member))).Id;
        Assert.Equal(NotOpen, (await AnswerAsync(Technician.Client, planned, Seal, 0, YesNo(Seal, true))).Refusal);

        var work = await StartedWorkAsync(procedure);
        var ofWork = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await ActAsync(Technician.Client, work, "hold", version => new { version, reason = "Other", note = "Waiting." });
        Assert.Equal(NotOpen, (await AnswerAsync(Technician.Client, ofWork, Seal, 0, YesNo(Seal, true))).Refusal);
        await ActAsync(Technician.Client, work, "resume");
        await AnswerAsync(ofWork, YesNo(Seal, true), Seal);
    }

    private static object Question(Guid id, object? visibleWhen = null) =>
        new { type = "yesNo", id, phase = "Work", label = $"Question {id}", isRequired = true, visibleWhen };

    private static JsonElement FieldOf(JsonElement inspection, Guid field) =>
        inspection.GetProperty("fields").EnumerateArray().Single(state => state.GetProperty("fieldId").GetGuid() == field);

    private static string? FaultOf(JsonElement inspection, Guid field) => TextOf(FieldOf(inspection, field), "fault");

    private async Task AssertWrongAsync(Guid id, Guid field, object answer, string fault)
    {
        var refused = await AnswerAsync(Technician.Client, id, field, 0, answer);
        Assert.Equal((HttpStatusCode.BadRequest, "inspection.wrong_answer"), refused.Refusal);
        Assert.Equal(fault, refused.Body.GetProperty("errors").GetProperty("answer")[0].GetString());
    }

    private Task<object?> RevisionsAsync(Guid id) =>
        Organization.ExecuteAsync("SELECT count(*) FROM org.inspection_answers WHERE inspection_id = $1", id);
}
