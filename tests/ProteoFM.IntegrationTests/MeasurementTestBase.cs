using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with a pump and a team, and helpers to measure a voltage of the pump.</summary>
public abstract class MeasurementTestBase(DatabaseFixture database) : MeterTestBase(database)
{
    protected const string Volt = "V";
    protected const string Voltage = "Voltage";
    protected const string AlarmTitle = "Correct the voltage";
    protected const decimal Highest = 250;

    protected MeasurementTermsBody VoltageTerms(DateTimeOffset? nextAt = null, Guid? device = null) =>
        new(ReadingTerms("Voltage of the pump", nextAt), 1, device, ReviewsInvalidDevice: true);

    protected async Task<Guid> AddMeasurementAsync(
        MeasurementTermsBody? terms = null, string kind = Voltage, Guid? asset = null, Guid? location = null)
    {
        var created = await Planner.PostAsync("measurements", new
        {
            assetId = location is null ? asset ?? Pump : (Guid?)null,
            locationId = location,
            kind,
            unit = Volt,
            terms = terms ?? VoltageTerms(),
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return MeasurementOf(created.Body).GetProperty("id").GetGuid();
    }

    /// <summary>A measurement of the pump that must not show more than 250 V.</summary>
    protected async Task<Guid> AddLimitedAsync(MeasurementTermsBody? terms = null)
    {
        var id = await AddMeasurementAsync(terms);
        await AddLimitAsync(id, Above(Highest));
        return id;
    }

    protected static LimitBody Above(decimal upper, DateTimeOffset? validFrom = null) =>
        new(validFrom, "Above", null, upper, MakesWork: true, AlarmTitle, "High");

    protected async Task AddLimitAsync(Guid id, LimitBody limit)
    {
        var added = await Planner.PostAsync($"measurements/{id}/limits", limit);
        Assert.True(added.Status == HttpStatusCode.OK, $"{added.Status} {added.Body}");
    }

    protected static JsonElement MeasurementOf(JsonElement details) => details.GetProperty("measurement");

    protected Task<JsonElement> ReadMeasurementAsync(Guid id) => Planner.ReadAsync($"measurements/{id}");

    protected Task<Answer> SendAsync(
        Guid id, decimal value, DateTimeOffset? at = null, Guid? work = null, SentReading? source = null,
        string unit = Volt, OrganizationClient? person = null) => (person ?? Technician).PostAsync(
            $"measurements/{id}/readings",
            new { value, unit, observedAt = at, workOrderId = work, origin = source?.Origin, externalId = source?.ExternalId });

    /// <summary>Somebody measures. Without a time it is one minute after everything before.</summary>
    protected async Task<JsonElement> MeasureAsync(
        Guid id, decimal value, DateTimeOffset? at = null, Guid? work = null, SentReading? source = null)
    {
        if (at is null)
        {
            Api.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var answer = await SendAsync(id, value, at ?? Now, work, source);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{value}: {answer.Status} {answer.Body}");
        return answer.Body;
    }

    protected static Guid ReadingOf(JsonElement recorded) => recorded.GetProperty("readingId").GetGuid();

    /// <summary>The alarms, the newest first.</summary>
    protected async Task<IReadOnlyList<JsonElement>> AlarmsAsync(Guid id, OrganizationClient? person = null) =>
        ItemsOf(await (person ?? Planner).ReadAsync($"measurements/{id}/alarms"));

    protected async Task<IReadOnlyList<JsonElement>> ReadingsAsync(Guid id, bool waiting = false) =>
        ItemsOf(await Planner.ReadAsync($"measurements/{id}/readings?waiting={(waiting ? "true" : "false")}"));

    protected static bool IsOpen(JsonElement alarm) => IsEmpty(alarm, "endedAt");

    protected static bool IsEmpty(JsonElement row, string name) => row.GetProperty(name).ValueKind == JsonValueKind.Null;

    protected static Guid WorkOf(JsonElement alarm) => alarm.GetProperty("work").GetProperty("id").GetGuid();

    protected sealed record MeasurementTermsBody(
        MeterTermsBody Reading, int Decimals, Guid? DeviceId, bool ReviewsInvalidDevice);

    protected sealed record LimitBody(
        DateTimeOffset? ValidFrom, string Operator, decimal? Lower, decimal? Upper, bool MakesWork, string? Title,
        string? Priority);

    protected sealed record SentReading(string Origin, string ExternalId);
}
