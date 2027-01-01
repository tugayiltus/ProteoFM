using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The story of one organization whose machines and sensors report by themselves: energy, stops, a proposal for the plan and
/// drafts of an assistant rest on the same data, nothing counts twice, and only people decide.
/// Runs alone, because the worker takes the events and samples of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class MachineDataStoryTests(DatabaseFixture database) : MachineTestBase(database)
{
    private const string Assistant = "assistant.example.test";
    private const string AssistantSettings = "settings/assistance";
    private const string Counter = "main";
    private const string Proposals = "interval-proposals";
    private const string Suggestions = "suggestions";
    private const int Hour = 3600;
    private const int HoursOfADay = 24;
    private const int Every = 60;
    private const int DaysOfPeriod = 200;
    private const int Stops = 8;
    private const int DaysBetweenStops = 20;

    // The worker asks a server that fails so many times. One more round shows that it asks no more.
    private const int Tries = 3;

    private static readonly TimeSpan OneHour = TimeSpan.FromHours(1);

    private readonly FakeDraftProvider drafter = new();
    private Guid secondPump;
    private Guid firstChannel;
    private Guid plan;
    private string samplesKey = null!;
    private string machineKey = null!;

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?> { ["Federation:ApprovedHosts:31"] = Assistant };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Fact]
    public async Task WhatMachinesSendLeadsToFiguresAndProposalsAndOnlyPeopleDecide()
    {
        secondPump = await AddAssetAsync("P-2");
        firstChannel = await AddCounterAsync(Pump);
        samplesKey = await ConnectAsync();
        machineKey = await SetUpAsync();
        plan = await PlanAsync(Daily() with { Every = Every });
        var published = Now;
        var day = Today.AddDays(1);

        await SendEnergyAsync(day);
        await AssertEnergyAsync(day);

        await GoToAsync(published.AddDays(DaysBetweenStops));
        await StopOnceAsync();
        for (var number = 2; number <= Stops; number++)
        {
            await GoToAsync(published.AddDays(number * DaysBetweenStops));
            Assert.Equal(
                [null, null],
                await ReviewsAsync(machineKey, Opened($"start-{number}", Now - (2 * OneHour)), Ended($"end-{number}", Now - OneHour)));
        }

        await GoToAsync(published.AddDays(DaysOfPeriod));
        await SumOldSamplesAsync();
        await AssertEnergyAsync(day);
        var proposal = await ProposeAsync();

        await AskNobodyAsync();
        await TurnDraftingAsync(isOn: true);
        await AcceptOneDraftAsync();
        await RejectOneDraftAsync();
        var open = await FailToDraftAsync();
        await TurnDraftingAsync(isOn: false);
        await AskNobodyAsync();

        await AssertOthersSeeNothingAsync(day, proposal, open);
        await AssertEnergyAsync(day);
    }

    /// <summary>A day with a gap at the first pump. At midnight the sensor goes to the second one and measures a whole day.</summary>
    private async Task SendEnergyAsync(DateOnly day)
    {
        var change = At(day.AddDays(1), 0);
        await GoToAsync(At(day.AddDays(1)));
        SampleBody[] morning = [.. HourlyFrom(At(day, 0), 100, 11)];
        await StoreAsync(samplesKey, morning);
        Assert.All(OutcomesOf(await PushAsync(samplesKey, morning)), outcome => Assert.Equal("Repeated", outcome));
        Assert.Equal(
            ["WrongUnit", "UnknownChannel"],
            OutcomesOf(await PushAsync(
                samplesKey,
                [SampleOf(Counter, At(day, Noon), 9999, "MWh"), SampleOf("nobody", At(day, Noon), 9999)])));

        var removed = await RemoveSensorAsync(firstChannel, change);
        Assert.True(removed.Status == HttpStatusCode.OK, $"{removed.Status} {removed.Body}");
        await AddCounterAsync(secondPump, change);

        // The evening of the first pump comes after the sensor left it.
        await StoreAsync(samplesKey, [.. HourlyFrom(At(day, 20 * 60), 150, 4)]);

        await GoToAsync(At(day.AddDays(2)));
        await StoreAsync(samplesKey, [.. HourlyFrom(change, 500, HoursOfADay + 1)]);
        Assert.Equal(11 + 4 + HoursOfADay + 1, await CountSamplesAsync());
    }

    /// <summary>
    /// The first pump used 10 and 3. What its counter went on in the gap of ten hours is told apart, and the hour from the
    /// last value to the end of its day is a gap too.
    /// </summary>
    private async Task AssertEnergyAsync(DateOnly day)
    {
        var next = day.AddDays(1);
        var first = await EnergyAsync(day, day);
        Assert.Equal((13m, 40m, 11L * Hour, false), UseOf(first, Pump));
        Assert.Equal((null, 0m, (long)HoursOfADay * Hour, false), UseOf(first, secondPump));

        var second = await EnergyAsync(next, next);
        Assert.Null(UseOf(second, Pump).Use);
        Assert.Equal(((decimal?)HoursOfADay, 0m, 0L, true), UseOf(second, secondPump));

        var site = Assert.Single((await EnergyAsync(day, next)).GetProperty("facilities").EnumerateArray());
        Assert.Equal((37m, 40m), (NumberOf(site, "use"), NumberOf(site, "useInGaps")));
        Assert.False(site.GetProperty("isComplete").GetBoolean());
    }

    /// <summary>One stop, told twice, with a message that nobody can place and one that comes too late.</summary>
    private async Task StopOnceAsync()
    {
        var (start, end) = (Opened("start-1", Now - (2 * OneHour)), Ended("end-1", Now - OneHour));
        Assert.Equal(["EndWithoutStart"], await ReviewsAsync(machineKey, Ended("lost", Now - (3 * OneHour))));
        Assert.Equal((0, 0), (await CountDowntimesAsync(), await CountWorkAsync()));

        Assert.Equal([null], await ReviewsAsync(machineKey, start));
        Assert.Equal(["Repeated"], OutcomesOf(await SendAsync(machineKey, start)));
        Assert.Equal(["OutOfOrder"], await ReviewsAsync(machineKey, Opened("late", Now - (2.5 * OneHour))));
        Assert.Null(EndOf(await OnlyDowntimeAsync()));

        Assert.Equal([null], await ReviewsAsync(machineKey, end));
        Assert.Equal(["Repeated", "Repeated"], OutcomesOf(await SendAsync(machineKey, start, end)));
        Assert.Equal(end.OccurredAt, EndOf(await OnlyDowntimeAsync()));
        Assert.Equal(1, await CountWorkAsync());

        var waiting = await EventsAsync("&needsReview=true");
        Assert.Equal(2, waiting.Count);
        foreach (var message in waiting)
        {
            var reviewed = await Planner.PostAsync(
                $"machine-events/{message.GetProperty("id").GetGuid()}/review",
                new { version = message.GetProperty("version").GetInt32(), note = "The controller was restarted." });
            Assert.True(reviewed.Status == HttpStatusCode.OK, $"{reviewed.Status} {reviewed.Body}");
        }

        Assert.Empty(await EventsAsync("&needsReview=true"));
        Assert.Equal((1, 1), (await CountDowntimesAsync(), await CountWorkAsync()));
    }

    /// <summary>The samples are over by now. Only their sums stay. A run sums one day of a channel.</summary>
    private async Task SumOldSamplesAsync()
    {
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<SampleSweep>().RunAsync(Token) > 0)
        {
        }

        Assert.Equal(0, await CountSamplesAsync());
    }

    /// <summary>Eight stops of an hour in 200 days are 876 minutes in a year. The proposal changes nothing by itself.</summary>
    private async Task<Guid> ProposeAsync()
    {
        Assert.Equal(Stops, await CountDowntimesAsync());
        var before = (await ReadPlanAsync(plan)).GetRawText();

        var created = await Planner.PostAsync(Proposals, new { planId = plan });

        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        Assert.Equal(Stops, created.Body.GetProperty("failures").GetInt32());
        Assert.Equal((Every, 876), SideOf(created.Body, "present"));
        Assert.Equal((Every / 2, 438), SideOf(created.Body, "proposed"));
        Assert.Equal(before, (await ReadPlanAsync(plan)).GetRawText());
        return created.Id;
    }

    /// <summary>An assistant that is off gets no question, and the suggestion is there for a person all the same.</summary>
    private async Task AskNobodyAsync()
    {
        var calls = drafter.Calls.Count;
        var id = await SuggestAsync();
        await DraftAsync();
        Assert.Equal(("Off", "Open"), await StateOfAsync(id));
        Assert.Equal(calls, drafter.Calls.Count);
    }

    private async Task AcceptOneDraftAsync()
    {
        drafter.Answer = _ => new DraftAnswer(
            [
                new(SuggestionFields.Title, "Look at the motor", 1), new(SuggestionFields.WorkType, $"{WorkType}", 1),
                new(SuggestionFields.Priority, "High", 1),
            ],
            []);
        var works = await CountWorkAsync();
        var id = await SuggestAsync();
        await DraftAsync();
        Assert.Equal(("Done", "Open"), await StateOfAsync(id));
        Assert.Equal(works, await CountWorkAsync());

        var approved = await ApproveAsync(Planner, id, await VersionOfAsync(id));

        Assert.True(approved.Status == HttpStatusCode.OK, $"{approved.Status} {approved.Body}");
        var work = approved.Body.GetProperty("decision").GetProperty("workOrder").GetProperty("id").GetGuid();
        Assert.Equal("Look at the motor", await Organization.ExecuteAsync("SELECT title FROM org.work_orders WHERE id = $1", work));
        Assert.Equal((works + 1, Stops), (await CountWorkAsync(), await CountDowntimesAsync()));
    }

    private async Task RejectOneDraftAsync()
    {
        var works = await CountWorkAsync();
        var id = await SuggestAsync();
        await DraftAsync();
        Assert.Equal(("Done", "Open"), await StateOfAsync(id));

        var rejected = await Planner.PostAsync(
            $"{Suggestions}/{id}/reject", new { version = await VersionOfAsync(id), reason = "Nothing is wrong there." });

        Assert.True(rejected.Status == HttpStatusCode.OK, $"{rejected.Status} {rejected.Body}");
        Assert.Equal(("Done", "Rejected"), await StateOfAsync(id));
        Assert.Equal((works, Stops), (await CountWorkAsync(), await CountDowntimesAsync()));
    }

    /// <summary>A server that fails and one that answers too late: the suggestion says so, and work goes on without it.</summary>
    private async Task<Guid> FailToDraftAsync()
    {
        var open = Guid.Empty;
        foreach (var error in new Exception[] { new HttpRequestException("Broken."), new TaskCanceledException("Too late.") })
        {
            var calls = drafter.Calls.Count;
            drafter.Answer = _ => throw error;
            open = await SuggestAsync();
            await DraftAsync(Tries + 1);
            Assert.Equal(("Failed", "Open"), await StateOfAsync(open));
            Assert.Equal(calls + Tries, drafter.Calls.Count);
        }

        var works = await CountWorkAsync();
        await CreateWorkAsync();
        Assert.Equal(works + 1, await CountWorkAsync());
        return open;
    }

    /// <summary>The second organization names its machine like the first one, and still gets none of its messages.</summary>
    private async Task AssertOthersSeeNothingAsync(DateOnly day, Guid proposal, Guid suggestion)
    {
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);
        string[] lists =
        [
            "channels", "machine-events", "machine-codes", "machine-devices", "integrations/connectors", Proposals, Suggestions,
        ];
        foreach (var path in lists)
        {
            Assert.Empty(ItemsOf(await stranger.ReadAsync(path)));
        }

        var before = await StateAsync(suggestion, proposal);
        var decision = new { version = 1, reason = "It fits." };
        foreach (var person in new[] { stranger, Technician })
        {
            var refusal = person == stranger ? NotFound : NotAllowed;
            Assert.Equal(refusal, (await person.PostAsync($"{Proposals}/{proposal}/accept", decision)).Refusal);
            Assert.Equal(refusal, (await person.PostAsync(
                $"channels/{firstChannel}/remove", new { version = 1, removedAt = Now, reason = "Broken." })).Refusal);
            Assert.Equal(refusal, (await person.PostAsync($"{Suggestions}/{suggestion}/reject", decision)).Refusal);
            Assert.Equal(refusal, (await ApproveAsync(person, suggestion, version: 1)).Refusal);
        }

        Assert.Empty((await EnergyAsync(day, day.AddDays(1), stranger)).GetProperty("facilities").EnumerateArray());
        foreach (var path in new[]
        {
            $"channels/{firstChannel}", $"channels/{firstChannel}/samples", SeriesPath($"channels/{firstChannel}", day, day),
            DowntimesOf(Pump), $"assets/{Pump}/signals", $"{Proposals}/{proposal}", $"{Suggestions}/{suggestion}",
        })
        {
            Assert.Equal(NotFound, (await stranger.GetAsync(path)).Refusal);
        }

        Assert.Equal(before, await StateAsync(suggestion, proposal));

        await AddSameMachineAsync(other, stranger);
        Assert.Equal([null], await ReviewsAsync(machineKey, Opened("last", Now)));
        Assert.Equal(Stops + 1, await CountDowntimesAsync());
        Assert.Equal(0L, await other.ExecuteAsync("SELECT count(*) FROM org.machine_events WHERE tenant_id = $1", other.Id));
        Assert.Equal(0L, await other.ExecuteAsync("SELECT count(*) FROM org.downtimes WHERE tenant_id = $1", other.Id));
    }

    private static async Task AddSameMachineAsync(TestOrganization other, OrganizationClient stranger)
    {
        var category = await stranger.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await stranger.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = other.FacilityId,
            criticality = "Low",
        });
        var device = await stranger.PostAsync(
            "machine-devices", new { sourceSystem = Controller, key = Machine, assetId = asset.Id });
        Assert.True(device.Status == HttpStatusCode.Created, $"{device.Status} {device.Body}");
    }

    private async Task<Guid> AddCounterAsync(Guid asset, DateTimeOffset? installedAt = null) => await AddChannelAsync(
        ChannelOf(await AddEnergyMeterAsync(asset), Counter, expected: Hour, installedAt: installedAt));

    private static IEnumerable<SampleBody> HourlyFrom(DateTimeOffset start, decimal first, int count) =>
        Enumerable.Range(0, count).Select(hour => SampleOf(Counter, start.AddHours(hour), first + hour));

    private static (decimal? Use, decimal UseInGaps, long GapSeconds, bool IsComplete) UseOf(JsonElement energy, Guid asset)
    {
        var row = energy.GetProperty("assets").EnumerateArray()
            .Single(item => item.GetProperty("asset").GetProperty("id").GetGuid() == asset);
        return (NumberOf(row, "use"), row.GetProperty("useInGaps").GetDecimal(), row.GetProperty("gapSeconds").GetInt64(),
            row.GetProperty("isComplete").GetBoolean());
    }

    private static (int Every, int Downtime) SideOf(JsonElement proposal, string side) => (
        proposal.GetProperty(side).GetProperty("every").GetInt32(),
        proposal.GetProperty(side).GetProperty("downtimeMinutes").GetInt32());

    private async Task TurnDraftingAsync(bool isOn)
    {
        var version = (await Admin.ReadAsync(AssistantSettings)).GetProperty("version").GetInt32();
        var address = $"https://{Assistant}";
        var saved = await Admin.PutAsync(AssistantSettings, new
        {
            transcription = new { isOn = false, address, key = (string?)null },
            drafting = new { isOn, address, key = (string?)null },
            sendsSensitive = false,
            version,
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"{saved.Status} {saved.Body}");
    }

    private async Task<Guid> SuggestAsync()
    {
        var made = await Planner.PostAsync(Suggestions, new
        {
            kind = "Text",
            language = "en",
            facilityId = Organization.FacilityId,
            categoryId = Category,
            assetId = Pump,
            text = "The motor stood still again.",
        });
        Assert.True(made.Status == HttpStatusCode.Created, $"{made.Status} {made.Body}");
        return made.Id;
    }

    /// <summary>Hands every event of this moment to the worker, also those that wait for a new try.</summary>
    private async Task DraftAsync(int rounds = 1)
    {
        for (var round = 0; round < rounds; round++)
        {
            await Organization.ExecuteAsync(
                "UPDATE platform.outbox SET available_at = occurred_at WHERE tenant_id = $1 AND processed_at IS NULL",
                Organization.Id);
            await DeliverAsync(services => services.RemoveAll<IDraftProvider>().AddSingleton<IDraftProvider>(drafter));
        }
    }

    private async Task<(string? Draft, string? State)> StateOfAsync(Guid suggestion)
    {
        var read = await Planner.ReadAsync($"{Suggestions}/{suggestion}");
        return (TextOf(read, "draft"), TextOf(read, "state"));
    }

    private async Task<int> VersionOfAsync(Guid suggestion) =>
        (await Planner.ReadAsync($"{Suggestions}/{suggestion}")).GetProperty("version").GetInt32();

    private static Task<Answer> ApproveAsync(OrganizationClient person, Guid suggestion, int version) => person.PostAsync(
        $"{Suggestions}/{suggestion}/approve",
        new { version, assignment = (object?)null, start = (object?)null, proof = (object?)null });

    private async Task<string> StateAsync(Guid suggestion, Guid proposal) => string.Join('\n',
        (await Planner.ReadAsync($"{Suggestions}/{suggestion}")).GetRawText(),
        (await Planner.ReadAsync($"{Proposals}/{proposal}")).GetRawText(),
        (await ReadPlanAsync(plan)).GetRawText(), (await ReadChannelAsync(firstChannel)).GetRawText());
}
