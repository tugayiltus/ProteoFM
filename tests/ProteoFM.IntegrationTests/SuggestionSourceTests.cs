using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Findings and measured values as sources, and the work that they have already (I3-E).</summary>
[Collection(nameof(RunsAlone))]
public sealed class SuggestionSourceTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : SuggestionTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    [Fact]
    public async Task AFindingThatHasWorkLeadsToThatWork()
    {
        var finding = await WriteFindingAsync();
        var work = await OrderAsync(finding);
        var works = await CountAsync(Works);

        var led = await SuggestFromAsync("Finding", finding);

        Assert.Equal((HttpStatusCode.OK, work), (led.Status, led.Id));
        Assert.NotNull(TextOf(led.Body, "number"));
        Assert.Equal(0L, await CountAsync("org.suggestions"));
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task WorkThatCameWhileTheSuggestionWaitedIsTheWorkOfTheApproval()
    {
        var finding = await WriteFindingAsync();
        var id = Made(await SuggestFromAsync("Finding", finding)).Id;
        var work = await OrderAsync(finding);
        var works = await CountAsync(Works);

        var approved = await ApproveAsync(id);

        Assert.Equal(work, WorkOf(approved));
        Assert.True(approved.Body.GetProperty("decision").GetProperty("isExistingWork").GetBoolean());
        Assert.Equal(works, await CountAsync(Works));
    }

    [Fact]
    public async Task TwoSuggestionsOfOneFindingMakeOneWorkAtTheSameTime()
    {
        var finding = await WriteFindingAsync();
        var first = Made(await SuggestFromAsync("Finding", finding)).Id;
        var second = Made(await SuggestFromAsync("Finding", finding)).Id;
        var works = await CountAsync(Works);

        var answers = await Task.WhenAll(ApproveAsync(first), ApproveAsync(second, Admin));

        Assert.Equal(WorkOf(answers[0]), WorkOf(answers[1]));
        Assert.Single(answers, answer => answer.Body.GetProperty("decision").GetProperty("isExistingWork").GetBoolean());
        Assert.Equal(works + 1, await CountAsync(Works));
        Assert.Equal(
            WorkOf(answers[0]),
            await Organization.ExecuteAsync("SELECT corrective_work_order_id FROM org.findings WHERE id = $1", finding));
    }

    [Fact]
    public async Task AFindingFillsTheFieldsByItself()
    {
        var finding = await WriteFindingAsync("The door sticks.");

        var read = await ReadAsync(Made(await SuggestFromAsync("Finding", finding)).Id);

        Assert.Empty(read.GetProperty("missing").EnumerateArray());
        Assert.Equal("The door sticks.", ValueOf(read, SuggestionFields.Summary));
        Assert.Equal(
            ("rule", "severity", "title"),
            (SourceOf(read, SuggestionFields.WorkType), SourceOf(read, SuggestionFields.Priority),
                SourceOf(read, SuggestionFields.Summary)));
        Assert.Equal(finding, read.GetProperty("source").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task AChangedFindingNeedsANewSuggestion()
    {
        var works = await CountAsync(Works);
        var finding = await WriteFindingAsync();
        var id = Made(await SuggestFromAsync("Finding", finding)).Id;
        var saved = await Admin.PostAsync($"{Findings}/{finding}/assign", new
        {
            version = (int)(await Organization.ExecuteAsync("SELECT version FROM org.findings WHERE id = $1", finding))!,
            severity = "High",
            responsibleId = (await Admin.MemberAsync(Planner.Email)),
            dueAt = Api.Clock.GetUtcNow().AddDays(3),
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"assign: {saved.Status} {saved.Body}");

        Assert.Equal(SourceChanged, (await ApproveAsync(id)).Refusal);
        Assert.Equal(works, await CountAsync(Works));
    }

    /// <summary>The cause that a person confirmed is shown next to the suggestion, and no suggestion writes it.</summary>
    [Fact]
    public async Task TheConfirmedCauseComesOnlyFromAPerson()
    {
        var finding = await WriteFindingAsync();
        var id = Made(await SuggestFromAsync("Finding", finding)).Id;
        WorkOf(await ApproveAsync(id));
        Assert.Equal(0L, await CountAsync("org.finding_corrections"));
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(id)).GetProperty("confirmedCause").ValueKind);
    }

    [Fact]
    public async Task AMeasuredValueOutsideItsLimitsBecomesOneWork()
    {
        var asset = await AddAssetAsync("GEN-100", "Generator");
        var alarm = await AlarmAsync(asset);
        var works = await CountAsync(Works);
        var first = Made(await SuggestFromAsync("Measurement", alarm)).Id;
        var second = Made(await SuggestFromAsync("Measurement", alarm)).Id;

        var read = await ReadAsync(first);
        Assert.Equal($"{asset}", ValueOf(read, SuggestionFields.Asset));
        Assert.Equal("Voltage of the generator: 260 V", ValueOf(read, SuggestionFields.Summary));
        Assert.Equal(
            ("meter.name", "reading"),
            (SourceOf(read, SuggestionFields.Title), SourceOf(read, SuggestionFields.Summary)));
        await ChangeAsync(first, ("priority", "High"));

        var work = WorkOf(await ApproveAsync(first));

        Assert.Equal(work, WorkOf(await ApproveAsync(second)));
        Assert.Equal(work, (await SuggestFromAsync("Measurement", alarm)).Id);
        Assert.Equal(works + 1, await CountAsync(Works));
    }

    /// <summary>An alarm knows its work only through the reading.</summary>
    [Fact]
    public async Task AValueStaysInsideWhenTheWorkOfItsReadingBecameSensitive()
    {
        await TurnOnAsync();
        var alarm = await AlarmAsync(await AddAssetAsync("GEN-100", "Generator"));
        var work = await SaveWorkAsync();
        await Organization.ExecuteAsync(
            """
            UPDATE org.meter_readings SET work_order_id = $2
            WHERE id = (SELECT reading_id FROM org.measurement_alarms WHERE id = $1)
            """,
            alarm, work);
        var open = Made(await SuggestFromAsync("Measurement", alarm)).Id;
        await DeliverAsync();
        Assert.Single(Drafter.Calls);

        var id = Made(await SuggestFromAsync("Measurement", alarm)).Id;
        Assert.Equal("Waiting", TextOf(await ReadAsync(id), "draft"));
        var secret = await AddCategoryAsync();
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(secret, await CreateTeamAsync(Planner.Member))).Status);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, secret);
        await DeliverAsync();

        Assert.Single(Drafter.Calls);
        Assert.Equal("Withheld", TextOf(await ReadAsync(id), "draft"));
        Assert.NotEqual("Withheld", TextOf(await ReadAsync(open), "draft"));
    }

    private static string? SourceOf(JsonElement suggestion, string name) =>
        TextOf(FieldOf(suggestion, name), "sourceField");

    /// <summary>M4 makes the work of a finding once.</summary>
    private async Task<Guid> OrderAsync(Guid finding)
    {
        var made = await Admin.PostAsync($"{Findings}/{finding}/create-order", new { });
        Assert.True(made.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"order: {made.Status} {made.Body}");
        return (Guid)(await Organization.ExecuteAsync(
            "SELECT corrective_work_order_id FROM org.findings WHERE id = $1", finding))!;
    }

    /// <summary>A value above a limit that makes no work by itself.</summary>
    private async Task<Guid> AlarmAsync(Guid asset)
    {
        var technician = await SignInAsync("tech", Role.Technician);
        var team = await CreateTeamAsync(technician.Member);
        var created = await Planner.Client.PostAsync("measurements", new
        {
            assetId = asset,
            locationId = (Guid?)null,
            kind = "Voltage",
            unit = "V",
            terms = new
            {
                reading = new
                {
                    name = "Voltage of the generator",
                    intervalDays = 30,
                    nextReadingAt = Api.Clock.GetUtcNow().AddDays(30),
                    readingTitle = "Measure the voltage",
                    readingWorkTypeId = WorkType,
                    readingTeamId = team,
                },
                decimals = 1,
                deviceId = (Guid?)null,
                reviewsInvalidDevice = true,
            },
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"measurement: {created.Status} {created.Body}");
        var id = created.Body.GetProperty("measurement").GetProperty("id").GetGuid();
        var limited = await Planner.Client.PostAsync($"measurements/{id}/limits", new
        {
            validFrom = (DateTimeOffset?)null,
            @operator = "Above",
            lower = (decimal?)null,
            upper = 250,
            makesWork = false,
            title = (string?)null,
            priority = (string?)null,
        });
        Assert.True(limited.Status == HttpStatusCode.OK, $"limit: {limited.Status} {limited.Body}");
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        var read = await technician.Client.PostAsync($"measurements/{id}/readings", new
        {
            value = 260,
            unit = "V",
            observedAt = Api.Clock.GetUtcNow(),
            workOrderId = (Guid?)null,
            origin = (string?)null,
            externalId = (string?)null,
        });
        Assert.True(read.Status == HttpStatusCode.OK, $"reading: {read.Status} {read.Body}");
        var alarm = Assert.Single(ItemsOf(await Planner.Client.ReadAsync($"measurements/{id}/alarms")));
        Assert.Equal(JsonValueKind.Null, alarm.GetProperty("work").ValueKind);
        return alarm.GetProperty("id").GetGuid();
    }
}
