using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>A place with a program of rounds, and helpers to walk through them.</summary>
public abstract class InspectionRoundTestBase(DatabaseFixture database) : InspectionTestBase(database)
{
    protected const string Programs = "inspection-programs";
    protected const string Rounds = "inspection-rounds";
    protected const int Morning = 360;
    protected const int Hour = 60;

    protected static readonly (HttpStatusCode, string) NotNext = (HttpStatusCode.Conflict, "inspection_round.not_next");
    protected static readonly (HttpStatusCode, string) Missed = (HttpStatusCode.Conflict, "inspection_round.missed");

    /// <summary>The administrator, also after the clock moved.</summary>
    protected OrganizationClient Planner { get; private set; } = null!;

    /// <summary>The technician, also after the clock moved.</summary>
    protected OrganizationClient Walker { get; private set; } = null!;

    protected Guid Hall { get; private set; }

    protected DateOnly Today => DateOnly.FromDateTime(Api.Clock.GetUtcNow().UtcDateTime);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        (Planner, Walker) = (Admin, Technician.Client);
        Hall = await AddPlaceAsync("HALL", Organization.FacilityId);
    }

    protected async Task<Guid> AddPlaceAsync(string code, Guid parentId)
    {
        var created = await Admin.PostAsync("locations", new { kind = "Building", parentId, code, name = code });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    protected static DateTimeOffset At(DateOnly day, int minute = Morning) =>
        new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddMinutes(minute);

    /// <summary>One critical question that carries the whole score.</summary>
    protected Task<Guid> WeighedAsync() => PublishedWithAsync(
        new { type = "yesNo", id = Seal, phase = "Work", label = "Is the seal dry?", isRequired = true, weight = 1, isCritical = true });

    protected object Stop(Guid procedure, Guid? location = null, string? hint = null) => new
    {
        locationId = location ?? Hall,
        procedureId = procedure,
        assigneeId = Technician.Member,
        hint,
    };

    /// <summary>Every day at 06:00 UTC from tomorrow, with an hour to begin.</summary>
    protected Dictionary<string, object?> Daily(params object[] checkpoints) => new()
    {
        ["name"] = "Morning round",
        ["teamId"] = null,
        ["unit"] = nameof(RecurrenceUnit.Day),
        ["every"] = 1,
        ["startsOn"] = Today.AddDays(1),
        ["endsOn"] = null,
        ["localMinute"] = Morning,
        ["timeZone"] = "UTC",
        ["months"] = Array.Empty<int>(),
        ["skippedDays"] = Array.Empty<DateOnly>(),
        ["windowMinutes"] = Hour,
        ["isActive"] = true,
        ["checkpoints"] = checkpoints,
    };

    protected async Task<Answer> AddProgramAsync(Dictionary<string, object?> terms, Guid? facility = null)
    {
        var created = await Planner.PostAsync(Programs, new { facilityId = facility ?? Organization.FacilityId, terms });
        Assert.True(created.Status == HttpStatusCode.Created, $"program: {created.Status} {created.Body}");
        return created;
    }

    /// <summary>A round that the technician starts by hand, with one stop for each procedure.</summary>
    protected async Task<JsonElement> StartedRoundAsync(params Guid[] procedures)
    {
        var program = await AddProgramAsync(Daily([.. procedures.Select(procedure => Stop(procedure))]));
        var started = await Walker.PostAsync($"{Programs}/{program.Id}/rounds", new { });
        Assert.True(started.Status == HttpStatusCode.Created, $"round: {started.Status} {started.Body}");
        return started.Body;
    }

    protected static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    protected static JsonElement ItemOf(JsonElement details) => details.GetProperty("item");

    protected static IReadOnlyList<JsonElement> StopsOf(JsonElement round) =>
        [.. round.GetProperty("checkpoints").EnumerateArray()];

    protected static Task<Answer> OpenAsync(OrganizationClient person, JsonElement round, int index)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync($"{Rounds}/{IdOf(round)}/checkpoints/{IdOf(StopsOf(round)[index])}/open", new { });
    }

    protected static Task<Answer> SettleAsync(
        OrganizationClient person, JsonElement round, int index, string outcome, string? reason = "The hall is closed.")
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(
            $"{Rounds}/{IdOf(round)}/checkpoints/{IdOf(StopsOf(round)[index])}/settle", new { outcome, reason });
    }

    /// <summary>Opens the inspection of a stop, answers its question and hands it in.</summary>
    protected async Task InspectAsync(JsonElement round, int index, bool isDry)
    {
        var opened = await OpenAsync(Walker, round, index);
        Assert.True(opened.Status == HttpStatusCode.Created, $"open: {opened.Status} {opened.Body}");
        var answered = await AnswerAsync(Walker, opened.Id, Seal, 0, YesNo(Seal, isDry));
        Assert.True(answered.Status == HttpStatusCode.OK, $"answer: {answered.Status} {answered.Body}");
        var handedIn = await StepAsync(Walker, opened.Id, "submit");
        Assert.True(handedIn.Status == HttpStatusCode.OK, $"hand-in: {handedIn.Status} {handedIn.Body}");
    }

    protected Task<JsonElement> RoundAsync(JsonElement round) => Planner.ReadAsync($"{Rounds}/{IdOf(round)}");

    protected async Task<IReadOnlyList<JsonElement>> RoundsOfAsync(Guid program) =>
        ItemsOf(await Planner.ReadAsync($"{Rounds}?programId={program}"));

    /// <summary>Moves the clock and signs both people in again, because their sessions end meanwhile.</summary>
    protected async Task GoToAsync(DateTimeOffset time)
    {
        Api.Clock.Advance(time - Api.Clock.GetUtcNow());
        Planner = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        Walker = new OrganizationClient(await Api.SignInAsync(Organization, Technician.Email), Organization);
    }

    protected async Task SweepAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<InspectionRoundSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be made", StringComparison.Ordinal));
    }
}
