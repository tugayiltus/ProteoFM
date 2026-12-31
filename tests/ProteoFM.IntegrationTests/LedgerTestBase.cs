using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Work with four lines of cost: filters out, one back, labour and an outside service. The ledger lives in the test, so nothing
/// leaves the computer.
/// </summary>
public abstract class LedgerTestBase(DatabaseFixture database) : CostTestBase(database)
{
    protected const string Lines = "ledger-lines";
    private const string Connectors = "integrations/connectors";
    protected static readonly string[] BookCosts = ["BookCosts"];

    protected TestLedger Ledger { get; } = new();

    // The server only looks whether a ledger is set. The worker of the test gets the one above.
    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>(base.Settings)
    {
        ["Integrations:FakeLedgerFile"] = Path.Combine(TemporaryFolder, "ledger.jsonl"),
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await AddRateAsync(100);
    }

    protected Task<Answer> TryConnectAsync(string source, string[] scopes, params Guid[] sites) =>
        Admin.PostAsync(Connectors, new
        {
            name = $"System {source}",
            sourceSystem = source,
            scopes,
            facilityIds = sites is { Length: > 0 } ? sites : [Organization.FacilityId],
            validDays = 30,
        });

    protected async Task<Guid> ConnectAsync(string source = "books", string[]? scopes = null, params Guid[] sites) =>
        (await SucceedAsync(TryConnectAsync(source, scopes ?? BookCosts, sites), HttpStatusCode.Created))
            .Body.GetProperty("connector").GetProperty("id").GetGuid();

    protected async Task RevokeAsync(Guid connector) => await SucceedAsync(Admin.PostAsync(
        $"{Connectors}/{connector}/revoke", new { version = await VersionOfAsync("connectors", connector) }));

    protected async Task<Guid> AddFourLinesAsync()
    {
        var work = await StartWorkAsync(Machine);
        var issue = await IssueAsync(work, 3);
        await ReturnAsync(issue, 1);
        await AddTimeAsync(work);
        await AddServiceAsync(work, 900);
        return work;
    }

    protected Task<Guid> AddServiceAsync(Guid work, decimal amount) =>
        AddCostAsync(amount, new { kind = "OutsideService", workOrderId = work, departmentId = Department });

    protected async Task TakeBackAsync(Guid cost) => await SucceedAsync(
        Admin.PostAsync($"{Costs}/{cost}/reverse", new { reason = "Wrong invoice" }), HttpStatusCode.Created);

    protected async Task<string> NumberOfAsync(Guid work) => (string)(await Organization.ExecuteAsync(
        "SELECT year || '-' || lpad(sequence::text, 5, '0') FROM org.work_orders WHERE id = $1", work))!;

    protected async Task<Answer> TrySendAsync(Guid connector, Guid work, OrganizationClient? person = null) =>
        await (person ?? Admin).PostAsync(
            Lines, new { connectorId = connector, workOrderNumber = await NumberOfAsync(work) });

    /// <returns>How many lines are new.</returns>
    protected async Task<int> SendAsync(Guid connector, Guid work) =>
        (await SucceedAsync(TrySendAsync(connector, work))).Body.GetProperty("added").GetInt32();

    protected async Task<IReadOnlyList<JsonElement>> LinesOfAsync(Guid work, OrganizationClient? person = null) =>
        ItemsOf(await (person ?? Admin).ReadAsync($"{Lines}?workOrderId={work}"));

    protected async Task<JsonElement> LineOfAsync(Guid work, string kind) =>
        Assert.Single(await LinesOfAsync(work), line => TextOf(line, "kind") == kind);

    protected static Task<Answer> RepeatAsync(OrganizationClient person, JsonElement line)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(
            $"{Lines}/{line.GetProperty("id").GetGuid()}/repeat", new { version = line.GetProperty("version").GetInt32() });
    }

    /// <summary>Hands every event of this moment to as many workers at once.</summary>
    protected async Task DeliverAsync(int workers = 1)
    {
        await Organization.ExecuteAsync(
            "UPDATE platform.outbox SET available_at = occurred_at WHERE tenant_id = $1 AND processed_at IS NULL",
            Organization.Id);
        await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => WorkAsync()));

        async Task WorkAsync()
        {
            await using var worker = CreateLedgerWorker();
            while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
            {
            }
        }
    }

    protected ServiceProvider CreateLedgerWorker()
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .AddOutboxProcessing();
        services.RemoveAll<ILedgerAdapter>().AddSingleton<ILedgerAdapter>(Ledger);
        return services.BuildServiceProvider(validateScopes: true);
    }
}

/// <summary>Books what it gets once for each key, and does what the test says.</summary>
public sealed class TestLedger : ILedgerAdapter
{
    private readonly ConcurrentDictionary<Guid, string> numbers = [];

    /// <summary>Every request, also a repeated one.</summary>
    public ConcurrentQueue<LedgerPosting> Requests { get; } = [];

    /// <summary>What is in the ledger.</summary>
    public ConcurrentQueue<LedgerPosting> Booked { get; } = [];

    public Func<LedgerPosting, LedgerProblem?> Refuse { get; set; } = _ => null;

    /// <summary>The ledger books the line, and the answer never arrives.</summary>
    public bool LosesAnswers { get; set; }

    public bool IsReady => true;

    public async Task<LedgerAnswer> BookAsync(LedgerPosting posting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(posting);
        Requests.Enqueue(posting);

        // Long enough for another worker to come in between.
        await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken);
        if (!numbers.ContainsKey(posting.LineId) && Refuse(posting) is { } reason)
        {
            return LedgerAnswer.Refused(reason);
        }

        var number = numbers.GetOrAdd(posting.LineId, _ =>
        {
            Booked.Enqueue(posting);
            return string.Create(CultureInfo.InvariantCulture, $"N-{Booked.Count}");
        });
        return LosesAnswers ? throw new HttpRequestException("The line broke.") : LedgerAnswer.Accepted(number);
    }
}
