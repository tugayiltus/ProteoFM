using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds a form that measures one amount, a person who approves limits, and helpers to walk through periods.</summary>
public abstract class EnvironmentTestBase(DatabaseFixture database) : FindingTestBase(database)
{
    protected const string Obligations = "environment-obligations";
    protected const string AmountUnit = "m3";

    /// <summary>The days of one period, and the days after it in which a record is still in time.</summary>
    protected const int Week = 7;
    protected const int Grace = 2;

    protected static readonly Guid Amount = new("00000200-0000-0000-0000-000000000005");

    protected static readonly (HttpStatusCode, string) Replayed = (HttpStatusCode.Conflict, "idempotency.replayed");

    /// <summary>Approves limits, and is not the person who writes them.</summary>
    protected Person Approver { get; private set; } = null!;

    protected Guid Form { get; private set; }

    /// <summary>The first day of the first period.</summary>
    protected DateOnly First { get; private set; }

    protected DateOnly Today => DateOnly.FromDateTime(Api.Clock.GetUtcNow().UtcDateTime);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Approver = await SignInAsync("boss", Role.FacilityAdmin);
        Form = await PublishedWithAsync(AmountField());
        First = Today;
    }

    protected static object AmountField(string unit = AmountUnit, bool isRequired = true) => new
    {
        type = "number",
        id = Amount,
        phase = "Work",
        label = "Amount",
        unit,
        precision = 2,
        minimum = 0,
        maximum = 100_000,
        isRequired,
    };

    protected static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>One amount for each week from today, seen to by the technician.</summary>
    protected Dictionary<string, object?> Weekly(params (string Field, object? Value)[] changes) => Changed(
        new Dictionary<string, object?>
        {
            ["facilityId"] = Organization.FacilityId,
            ["medium"] = nameof(EnvironmentMedium.Water),
            ["name"] = "Waste water",
            ["source"] = "The house rules, page 3",
            ["responsibleId"] = Technician.Member,
            ["teamId"] = null,
            ["procedureId"] = Form,
            ["fieldId"] = Amount,
            ["periodUnit"] = "Day",
            ["periodEvery"] = Week,
            ["startsOn"] = Text(Today),
            ["graceDays"] = Grace,
            ["endsOn"] = null,
        },
        changes);

    protected async Task<Guid> ObligationAsync(params (string Field, object? Value)[] changes)
    {
        var created = await Planner.Client.PostAsync(Obligations, Weekly(changes));
        Assert.True(created.Status == HttpStatusCode.Created, $"obligation: {created.Status} {created.Body}");
        return created.Body.GetProperty("item").GetProperty("id").GetGuid();
    }

    protected Task<JsonElement> ReadObligationAsync(Guid id) => Admin.ReadAsync($"{Obligations}/{id}");

    protected static Task<Answer> WriteLimitsAsync(
        OrganizationClient person, Guid id, decimal? least, decimal? most, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(
            $"{Obligations}/{id}/thresholds", new { least, most, basis = "Our own target for the year" }, key);
    }

    /// <summary>The planner writes new limits and another person approves them.</summary>
    protected async Task LimitAsync(Guid id, decimal? least, decimal? most)
    {
        var written = await WriteLimitsAsync(Planner.Client, id, least, most);
        Assert.True(written.Status == HttpStatusCode.OK, $"limits: {written.Status} {written.Body}");
        var approved = await DecideAsync(Approver.Client, id, NewestLimits(written.Body), "approve");
        Assert.True(approved.Status == HttpStatusCode.OK, $"approve: {approved.Status} {approved.Body}");
    }

    protected static Guid NewestLimits(JsonElement details) =>
        details.GetProperty("thresholds")[0].GetProperty("id").GetGuid();

    protected static Task<Answer> DecideAsync(OrganizationClient person, Guid id, Guid limits, string step)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync($"{Obligations}/{id}/thresholds/{limits}/{step}", new { reason = "Too wide." });
    }

    /// <summary>Opens the form of a period, counted from the first one.</summary>
    protected Task<Answer> OpenPeriodAsync(Guid id, int step = 0, string? key = null, OrganizationClient? person = null) =>
        (person ?? Technician.Client).PostAsync(
            $"{Obligations}/{id}/periods/{Text(First.AddDays(step * Week))}/record", new { }, key);

    /// <summary>Opens the form of a period, writes the amount and hands the form in.</summary>
    /// <returns>The inspection.</returns>
    protected async Task<Guid> RecordAsync(Guid id, decimal amount, int step = 0)
    {
        var inspection = await FilledAsync(id, amount, step);
        Done(await StepAsync(Technician.Client, inspection, "submit"));
        return inspection;
    }

    protected async Task<Guid> FilledAsync(Guid id, decimal amount, int step = 0)
    {
        var opened = await OpenPeriodAsync(id, step);
        Assert.True(opened.Status == HttpStatusCode.Created, $"record: {opened.Status} {opened.Body}");
        await AnswerAsync(opened.Id, new { type = "number", fieldId = Amount, value = amount }, Amount);
        return opened.Id;
    }

    /// <summary>The periods that have begun, the first one first.</summary>
    protected async Task<IReadOnlyList<JsonElement>> PeriodsAsync(Guid id) =>
        [.. ItemsOf(await Admin.ReadAsync($"{Obligations}/{id}/periods?pageSize=100")).Reverse()];

    protected async Task<IReadOnlyList<string?>> StatesAsync(Guid id) =>
        [.. (await PeriodsAsync(id)).Select(row => TextOf(row, "state"))];

    protected async Task<IReadOnlyList<JsonElement>> BreachesAsync(Guid id) =>
        [.. (await ReadObligationAsync(id)).GetProperty("breaches").EnumerateArray()];

    protected static JsonElement CountsOf(JsonElement details) => details.GetProperty("item").GetProperty("counts");

    protected static int Count(JsonElement counts, string name) => counts.GetProperty(name).GetInt32();

    protected Task<Answer> AddDocumentAsync(
        Guid id, DateOnly? until, Guid? renews = null, OrganizationClient? person = null, string? key = null) =>
        (person ?? Planner.Client).PostAsync(
            $"{Obligations}/{id}/documents",
            new
            {
                name = "Discharge permit",
                documentNumber = "D-1",
                validUntil = until is { } day ? Text(day) : null,
                renewsId = renews,
            },
            key);

    protected static JsonElement NewestDocument(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        Assert.True(answer.Status == HttpStatusCode.OK, $"document: {answer.Status} {answer.Body}");
        return answer.Body.GetProperty("documents")[0];
    }

    protected ServiceProvider CreateWorker() => new ServiceCollection()
        .AddSingleton<IConfiguration>(
            new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Settings).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddDueSweep()
        .AddOutboxProcessing()
        .BuildServiceProvider(validateScopes: true);

    /// <summary>Takes the obligations of every organization, so the class of the test runs alone.</summary>
    protected async Task LookAsync() => Assert.DoesNotContain(await LookAndLogAsync(), IsFault);

    /// <summary>Whether the line says that the worker had to leave an obligation as it was.</summary>
    protected static bool IsFault(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.Contains("could not be looked at", StringComparison.Ordinal);
    }

    /// <returns>What the worker has logged.</returns>
    protected async Task<IReadOnlyList<string>> LookAndLogAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<EnvironmentSweep>().RunAsync(Token);
        return [.. logs.Lines];
    }

    /// <summary>The notifications of a kind that a person has after the waiting events were delivered.</summary>
    protected async Task<IReadOnlyList<JsonElement>> ToldAsync(OrganizationClient person, string kind)
    {
        ArgumentNullException.ThrowIfNull(person);
        await using var worker = CreateWorker();
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }

        return [.. ItemsOf(await person.ReadAsync("notifications")).Where(row => TextOf(row, "kind") == kind)];
    }
}
