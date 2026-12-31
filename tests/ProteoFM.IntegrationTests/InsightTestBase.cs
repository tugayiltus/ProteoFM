using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A planner who lets data be explained, with a measured pump and a filled inspection (ADR-0085).</summary>
public abstract class InsightTestBase(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail)
{
    protected const string Insights = "insights";
    protected const string Guess = "The filter may be dirty.";
    protected const string Runs = "org.analysis_runs";

    protected static readonly (HttpStatusCode, string) IsOff = (HttpStatusCode.Conflict, "insight.off");
    protected static readonly (HttpStatusCode, string) IsWithheld = (HttpStatusCode.Conflict, "insight.withheld");
    protected static readonly (HttpStatusCode, string) TooLittle = (HttpStatusCode.Conflict, "insight.too_little_data");
    protected static readonly (HttpStatusCode, string) IsDecided = (HttpStatusCode.Conflict, "insight.decided");
    protected static readonly (HttpStatusCode, string) Changed409 = (HttpStatusCode.Conflict, "insight.source_changed");
    protected static readonly (HttpStatusCode, string) NoDraft = (HttpStatusCode.Conflict, "insight.no_draft");

    /// <summary>Another person whose readings and answers are explained.</summary>
    protected Person Technician { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Technician = await SignInAsync("tech", Role.Technician);
        Drafter.Answer = _ => Explaining(Guess);
    }

    protected Task<Answer> AllowAsync(params (string Field, object? Value)[] changes) =>
        TurnOnAsync([("explains", true), .. changes]);

    protected static DraftAnswer Explaining(params string[] texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return new DraftAnswer([.. texts.Select(text => new DraftedField("explanation", text, 0.5))], []) { Model = "test-1" };
    }

    /// <summary>A voltage of a new asset that must not show more than 250 V.</summary>
    protected async Task<Guid> AddMeterAsync(Guid? facility = null, string name = "Voltage of the pump")
    {
        var asset = await AddAssetAsync($"A-{Guid.NewGuid():N}"[..12], "Pump", facility);
        var team = await CreateTeamAsync(Technician.Member);
        var created = await Planner.Client.PostAsync("measurements", new
        {
            assetId = asset,
            kind = "Voltage",
            unit = "V",
            terms = new
            {
                reading = new
                {
                    name,
                    intervalDays = 30,
                    nextReadingAt = Api.Clock.GetUtcNow().AddDays(30),
                    readingTitle = "Read the voltage",
                    readingWorkTypeId = WorkType,
                    readingTeamId = team,
                },
                decimals = 1,
                reviewsInvalidDevice = true,
            },
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"measurement: {created.Status} {created.Body}");
        var id = created.Body.GetProperty("measurement").GetProperty("id").GetGuid();
        var limited = await Planner.Client.PostAsync($"measurements/{id}/limits", new
        {
            @operator = "Above",
            upper = 250,
            makesWork = true,
            title = "Correct the voltage",
            priority = "High",
        });
        Assert.True(limited.Status == HttpStatusCode.OK, $"limit: {limited.Status} {limited.Body}");
        return id;
    }

    /// <summary>One reading in each minute.</summary>
    protected async Task MeasureAsync(Guid meter, params decimal[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var value in values)
        {
            Api.Clock.Advance(TimeSpan.FromMinutes(1));
            var sent = await Technician.Client.PostAsync(
                $"measurements/{meter}/readings", new { value, unit = "V", observedAt = Api.Clock.GetUtcNow() });
            Assert.True(sent.Status == HttpStatusCode.OK, $"{value}: {sent.Status} {sent.Body}");
        }
    }

    protected async Task<Guid> MeasuredAsync()
    {
        var meter = await AddMeterAsync();
        await MeasureAsync(meter, 230, 231, 229, 260, 230);
        return meter;
    }

    /// <summary>An inspection with yes or no questions, of which the technician answered the first ones.</summary>
    protected async Task<(Guid Id, Guid[] Fields)> InspectedAsync(int questions, int answered, string label = "Question")
    {
        Guid[] fields = [.. Enumerable.Range(0, questions).Select(_ => Guid.NewGuid())];
        var procedure = await PublishedWithAsync([.. fields.Select((id, index) =>
            new { type = "yesNo", id, phase = "Work", label = $"{label} {(char)('A' + index)}", isRequired = true })]);
        var begun = await Technician.Client.PostAsync("inspections", new
        {
            facilityId = Organization.FacilityId,
            procedure = new { procedureId = procedure, number = 1 },
            assigneeId = Technician.Member,
        });
        Assert.True(begun.Status == HttpStatusCode.Created, $"inspection: {begun.Status} {begun.Body}");
        foreach (var field in fields.Take(answered))
        {
            await AnswerAsync(begun.Id, field);
        }

        return (begun.Id, fields);
    }

    protected async Task AnswerAsync(Guid inspection, Guid field)
    {
        var saved = await Technician.Client.PutAsync(
            $"inspections/{inspection}/answers/{field}",
            new { version = 0, answer = new { type = "boolean", fieldId = field, value = true } });
        Assert.True(saved.Status == HttpStatusCode.OK, $"answer: {saved.Status} {saved.Body}");
    }

    protected static object OfMeter(Guid id) => new { kind = "Measurement", meterId = id };

    protected static object OfInspection(Guid id) => new { kind = "Inspection", inspectionId = id };

    protected async Task<JsonElement> PreviewAsync(object order)
    {
        var shown = await Planner.Client.PostAsync($"{Insights}/preview", order);
        Assert.True(shown.Status == HttpStatusCode.OK, $"preview: {shown.Status} {shown.Body}");
        return shown.Body;
    }

    protected async Task<Answer> TryStartAsync(object order, OrganizationClient? person = null) =>
        await (person ?? Planner.Client).PostAsync(
            Insights, new { order, digest = TextOf(await PreviewAsync(order), "digest") });

    /// <summary>A run that waits for the worker.</summary>
    protected async Task<Guid> StartAsync(object order)
    {
        var started = await TryStartAsync(order);
        Assert.True(started.Status == HttpStatusCode.Created, $"start: {started.Status} {started.Body}");
        return started.Id;
    }

    /// <summary>A run with its answer.</summary>
    protected async Task<Guid> ExplainAsync(object order)
    {
        var id = await StartAsync(order);
        await DeliverAsync();
        return id;
    }

    protected Task<JsonElement> ReadRunAsync(Guid id) => Planner.Client.ReadAsync($"{Insights}/{id}");

    protected async Task<Answer> AcceptAsync(Guid id, int? version = null, OrganizationClient? person = null) =>
        await (person ?? Planner.Client).PostAsync(
            $"{Insights}/{id}/accept", new { version = version ?? await RunVersionAsync(id) });

    protected async Task<int> RunVersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.analysis_runs WHERE id = $1", id))!;

    protected async Task<string> RunStateAsync(Guid id) =>
        (string)(await Organization.ExecuteAsync("SELECT state FROM org.analysis_runs WHERE id = $1", id))!;

    protected static decimal? NumberOf(JsonElement run, string key) =>
        run.GetProperty("facts").EnumerateArray().Single(fact => TextOf(fact, "key") == key)
            .GetProperty("number").GetDecimal();

    protected static IReadOnlyList<string?> OpenOf(JsonElement run) =>
        [.. run.GetProperty("unanswered").EnumerateArray().Select(name => name.GetString())];
}
