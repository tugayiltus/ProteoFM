using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A pump that is a machine of an outside system, with one code that is a confirmed downtime.</summary>
public abstract class MachineTestBase(DatabaseFixture database) : ChannelTestBase(database)
{
    protected const string Controller = "plc";
    protected const string Machine = "press-1";
    protected const string StopCode = "E100";
    protected const string Meaning = "The motor stands still";
    protected const string Sending = "SendMachineEvents";

    protected static readonly (HttpStatusCode, string) NotAllowed = (HttpStatusCode.Forbidden, "auth.forbidden");

    protected static string DowntimesOf(Guid asset) => $"assets/{asset}/downtimes";

    /// <summary>What a planner says about a code that is a confirmed downtime.</summary>
    protected object StopTerms(string meaning = Meaning) =>
        new { meaning, isDowntime = true, workTypeId = WorkType, categoryId = Category, priority = "High" };

    protected static object PlainTerms(string meaning) => new { meaning, isDowntime = false };

    protected async Task<Guid> AddCodeAsync(string code = StopCode, object? terms = null)
    {
        var created = await Planner.PostAsync(
            "machine-codes", new { sourceSystem = Controller, code, terms = terms ?? StopTerms() });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Id;
    }

    protected async Task<Guid> AddDeviceAsync(Guid? asset = null, string key = Machine)
    {
        var created = await Planner.PostAsync(
            "machine-devices", new { sourceSystem = Controller, key, assetId = asset ?? Pump });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Id;
    }

    /// <summary>The code, the machine and the connection of the pump.</summary>
    protected async Task<string> SetUpAsync()
    {
        await AddCodeAsync();
        await AddDeviceAsync();
        return await ConnectMachinesAsync();
    }

    protected Task<string> ConnectMachinesAsync(params Guid[] sites) => ConnectAsync(Controller, Sending, sites);

    protected static EventBody Opened(
        string message, DateTimeOffset at, string code = StopCode, string device = Machine, string kind = "Downtime") =>
        new(message, device, code, kind, "Opened", at);

    protected static EventBody Ended(
        string message, DateTimeOffset at, string code = StopCode, string device = Machine, string kind = "Downtime") =>
        new(message, device, code, kind, "Ended", at);

    /// <summary>Sends messages the way a machine controller does: with a key and without a session.</summary>
    protected async Task<Answer> SendAsync(string? key, params EventBody[] events)
    {
        using var client = Api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/integrations/machine-events");
        if (key is not null)
        {
            request.Headers.Add("X-Integration-Key", key);
        }

        request.Content = JsonContent.Create(new { events });
        return await OrganizationClient.AnswerAsync(client.SendAsync(request, Token));
    }

    /// <summary>Sends messages that are all kept, and returns why a person has to look at each of them.</summary>
    protected async Task<string?[]> ReviewsAsync(string key, params EventBody[] events)
    {
        var answer = await SendAsync(key, events);
        Assert.Equal(Enumerable.Repeat("Stored", events.Length), OutcomesOf(answer));
        return [.. answer.Body.GetProperty("items").EnumerateArray().Select(row => TextOf(row, "review"))];
    }

    protected Task<long> CountDowntimesAsync() => CountAsync("SELECT count(*) FROM org.downtimes WHERE tenant_id = $1");

    protected Task<long> CountAlarmsAsync() => CountAsync("SELECT count(*) FROM org.machine_alarms WHERE tenant_id = $1");

    protected Task<long> CountEventsAsync() => CountAsync("SELECT count(*) FROM org.machine_events WHERE tenant_id = $1");

    protected async Task<IReadOnlyList<JsonElement>> DowntimeListAsync(Guid? asset = null) =>
        ItemsOf(await Planner.ReadAsync(DowntimesOf(asset ?? Pump)));

    protected async Task<JsonElement> OnlyDowntimeAsync() => Assert.Single(await DowntimeListAsync());

    protected static DateTimeOffset? EndOf(JsonElement downtime) =>
        IsEmpty(downtime.GetProperty("values"), "endedAt")
            ? null
            : downtime.GetProperty("values").GetProperty("endedAt").GetDateTimeOffset();

    /// <summary>The follow-up work of a downtime.</summary>
    protected static Guid FollowUpOf(JsonElement downtime) => WorkOf(downtime.GetProperty("values"));

    /// <summary>The state of a work and its version, which every change of the work raises.</summary>
    protected async Task<string> StateOfWorkAsync(Guid work) => (string)(await Organization.ExecuteAsync(
        "SELECT status || ' ' || version FROM org.work_orders WHERE id = $1", work))!;

    /// <summary>Work of a machine has no team, so a planner gives it to the technician, who does it and delivers it.</summary>
    protected async Task AssignAndDeliverAsync(Guid work)
    {
        await AssignAsync(work, Member);
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New motor." });
    }

    protected async Task<IReadOnlyList<JsonElement>> EventsAsync(string filter = "") =>
        ItemsOf(await Planner.ReadAsync($"machine-events?pageSize=100{filter}"));

    protected async Task<JsonElement> OpenAlarmAsync() => Assert.Single(
        (await Planner.ReadAsync($"assets/{Pump}/signals")).GetProperty("openAlarms").EnumerateArray());

    protected sealed record EventBody(
        string MessageId, string Device, string Code, string Kind, string State, DateTimeOffset OccurredAt);
}
