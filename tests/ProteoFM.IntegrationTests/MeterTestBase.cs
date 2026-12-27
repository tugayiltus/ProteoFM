using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Meters;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with a pump and a team, and helpers to read a meter of the pump.</summary>
public abstract class MeterTestBase(DatabaseFixture database) : MaintenanceTestBase(database)
{
    protected const string Hours = "h";
    protected const string Celsius = "°C";
    protected const int Interval = 30;

    protected Guid Team { get; private set; }

    protected DateTimeOffset Now => Api.Clock.GetUtcNow();

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Team = await CreateTeamAsync(Member);
    }

    protected MeterTermsBody ReadingTerms(string name = "Operating hours", DateTimeOffset? nextAt = null) => new(
        name, Interval, nextAt ?? Now.AddDays(Interval), "Read the meter of the pump", WorkType, Team);

    protected async Task<Guid> AddMeterAsync(
        string kind = "Counter", string unit = Hours, Guid? asset = null, DateTimeOffset? nextAt = null)
    {
        var created = await Planner.PostAsync(
            "meters", new { assetId = asset ?? Pump, unit, kind, terms = ReadingTerms(nextAt: nextAt) });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return MeterOf(created.Body).GetProperty("id").GetGuid();
    }

    protected static JsonElement MeterOf(JsonElement details) => details.GetProperty("meter");

    protected Task<JsonElement> ReadMeterAsync(Guid id) => Planner.ReadAsync($"meters/{id}");

    protected Task<Answer> ReadingAsync(
        Guid id, decimal value, DateTimeOffset? at = null, string unit = Hours, Guid? work = null, string? key = null,
        OrganizationClient? person = null) => (person ?? Technician).PostAsync(
            $"meters/{id}/readings", new { value, unit, observedAt = at, workOrderId = work }, key);

    protected async Task<JsonElement> RecordAsync(
        Guid id, decimal value, DateTimeOffset? at = null, string unit = Hours, Guid? work = null)
    {
        var answer = await ReadingAsync(id, value, at, unit, work);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{value}: {answer.Status} {answer.Body}");
        return answer.Body;
    }

    protected RuleBody Rule(decimal threshold, decimal? startValue = null) => new(
        threshold, startValue, "Service the pump", "Change the oil and the filter.", WorkType, Category, "High", Team);

    protected async Task<Guid> AddRuleAsync(Guid meter, string condition, RuleBody terms)
    {
        var added = await Planner.PostAsync($"meters/{meter}/rules", new { condition, terms });
        Assert.True(added.Status == HttpStatusCode.OK, $"{added.Status} {added.Body}");
        return added.Body.GetProperty("rules").EnumerateArray().Last().GetProperty("id").GetGuid();
    }

    protected async Task<JsonElement> ChangeRuleAsync(Guid meter, Guid rule, bool isActive, RuleBody terms)
    {
        var version = (await ReadRuleAsync(meter, rule)).GetProperty("version").GetInt32();
        var changed = await Planner.PutAsync($"meters/{meter}/rules/{rule}", new { version, isActive, terms });
        Assert.True(changed.Status == HttpStatusCode.OK, $"{changed.Status} {changed.Body}");
        return await ReadRuleAsync(meter, rule);
    }

    protected async Task<JsonElement> ReadRuleAsync(Guid meter, Guid rule) =>
        (await ReadMeterAsync(meter)).GetProperty("rules").EnumerateArray()
        .Single(row => row.GetProperty("id").GetGuid() == rule);

    protected async Task<Answer> ResetAsync(Guid id, decimal value, string reason = "A new counter.", DateTimeOffset? at = null) =>
        await Planner.PostAsync($"meters/{id}/reset", new
        {
            version = (await ReadMeterAsync(id)).GetProperty("version").GetInt32(),
            value,
            observedAt = at,
            reason,
        });

    protected async Task<IReadOnlyList<JsonElement>> HistoryAsync(Guid id) =>
        ItemsOf(await Planner.ReadAsync($"meters/{id}/history?pageSize=100"));

    protected Task<Answer> CorrectAsync(Guid id, Guid reading, decimal value, string reason = "Two digits were swapped.") =>
        Planner.PostAsync($"meters/{id}/readings/{reading}/correct", new { value, reason });

    /// <summary>The value that the meter shows now.</summary>
    protected async Task<decimal> PresentAsync(Guid id) =>
        MeterOf(await ReadMeterAsync(id)).GetProperty("present").GetProperty("value").GetDecimal();

    /// <summary>The work of a rule, the oldest first.</summary>
    protected async Task<IReadOnlyList<Guid>> RuleWorkAsync(Guid rule) => (Guid[])(await Organization.ExecuteAsync(
        "SELECT coalesce(array_agg(work_order_id ORDER BY period), '{}') FROM org.meter_crossings WHERE rule_id = $1", rule))!;

    /// <summary>The work that asked for a reading, the oldest first.</summary>
    protected async Task<IReadOnlyList<Guid>> ReadingWorkAsync(Guid meter) => (Guid[])(await Organization.ExecuteAsync(
        "SELECT coalesce(array_agg(work_order_id ORDER BY asked_at), '{}') FROM org.meter_reading_tasks WHERE meter_id = $1",
        meter))!;

    /// <summary>The asset gets another site. The work that exists stays where it is.</summary>
    protected Task MoveAssetAsync(Guid asset, Guid site) =>
        Organization.ExecuteAsync("UPDATE org.assets SET facility_id = $2 WHERE id = $1", asset, site);

    protected Task<long> CountWorkAsync() => CountAsync("SELECT count(*) FROM org.work_orders WHERE tenant_id = $1");

    protected async Task<long> CountAsync(string sql) => (long)(await Organization.ExecuteAsync(sql, Organization.Id))!;

    /// <summary>The technician does the work and delivers it.</summary>
    protected async Task DeliverWorkAsync(Guid work)
    {
        await ActAsync(Technician, work, "claim");
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New oil." });
    }

    protected async Task FinishAsync(Guid work)
    {
        await DeliverWorkAsync(work);
        await ActAsync(Planner, work, "close");
    }

    protected async Task AskForReadingsAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<MeterSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be asked for", StringComparison.Ordinal));
    }

    protected sealed record MeterTermsBody(
        string Name, int IntervalDays, DateTimeOffset NextReadingAt, string ReadingTitle, Guid ReadingWorkTypeId,
        Guid ReadingTeamId);

    protected sealed record RuleBody(
        decimal Threshold, decimal? StartValue, string Title, string Description, Guid WorkTypeId, Guid? CategoryId,
        string Priority, Guid TeamId);
}
