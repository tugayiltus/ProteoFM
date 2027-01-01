using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A pump with an energy meter, and an outside system that sends its values.</summary>
public abstract class ChannelTestBase(DatabaseFixture database) : MeasurementTestBase(database)
{
    protected const string KilowattHour = "kWh";
    protected const string Building = "bms";
    protected const string Samples = "integrations/samples";

    /// <summary>The seconds between two samples of a channel in these tests.</summary>
    protected const int Expected = 900;

    protected static readonly (HttpStatusCode, string) WrongUnit =
        (HttpStatusCode.UnprocessableEntity, "channel.unit_mismatch");

    protected Task<Guid> AddEnergyMeterAsync(Guid? asset = null) => AddMeterAsync(unit: KilowattHour, asset: asset);

    /// <summary>A counter at another site, where the technician is no member.</summary>
    protected async Task<Guid> AddFarMeterAsync(Guid site, string unit = KilowattHour, string kind = "Counter")
    {
        var asset = await AddAssetAsync($"P-{site:N}", site);
        var team = (await Admin.PostAsync("teams", new { facilityId = site, name = "Far" })).Id;
        var created = await Planner.PostAsync("meters", new
        {
            assetId = asset,
            unit,
            kind,
            terms = ReadingTerms() with { ReadingTeamId = team },
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return MeterOf(created.Body).GetProperty("id").GetGuid();
    }

    protected static object ChannelOf(
        Guid meter, string key, string quantity = "Energy", string unit = KilowattHour, string source = "Gateway",
        int? expected = Expected, bool isSubmeter = false, string system = Building,
        DateTimeOffset? installedAt = null) => new
        {
            meterId = meter,
            name = $"Channel {key}",
            quantity,
            unit,
            source,
            sourceSystem = system,
            key,
            expectedSeconds = expected,
            isSubmeter,
            installedAt,
        };

    protected static object ManualOf(Guid meter, string quantity = "Energy", string unit = KilowattHour) => new
    {
        meterId = meter,
        name = "By hand",
        quantity,
        unit,
        source = "Manual",
    };

    protected async Task<Guid> AddChannelAsync(object channel) =>
        ChannelIn(await CreatedAsync(channel)).GetProperty("id").GetGuid();

    protected async Task<JsonElement> CreatedAsync(object channel)
    {
        var created = await Planner.PostAsync("channels", channel);
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return created.Body;
    }

    protected static JsonElement ChannelIn(JsonElement details) => details.GetProperty("channel");

    protected Task<JsonElement> ReadChannelAsync(Guid id) => Planner.ReadAsync($"channels/{id}");

    protected async Task<bool> CountsAsync(Guid id) =>
        ChannelIn(await ReadChannelAsync(id)).GetProperty("counts").GetBoolean();

    protected async Task<Answer> CountChannelAsync(Guid id, string reason = "The gateway is more exact.") =>
        await Planner.PostAsync($"channels/{id}/count", new
        {
            version = (await ReadChannelAsync(id)).GetProperty("version").GetInt32(),
            reason,
        });

    protected async Task<Answer> UseChannelAsync(Guid id, bool isActive)
    {
        var before = await ReadChannelAsync(id);
        return await Planner.PutAsync($"channels/{id}", new
        {
            version = before.GetProperty("version").GetInt32(),
            name = TextOf(ChannelIn(before), "name"),
            expectedSeconds = Expected,
            isSubmeter = false,
            isActive,
        });
    }

    /// <summary>Records that the sensor of a channel left its machine.</summary>
    protected async Task<Answer> RemoveSensorAsync(
        Guid id, DateTimeOffset at, string reason = "It is needed at the other pump.") =>
        await Planner.PostAsync($"channels/{id}/remove", new
        {
            version = (await ReadChannelAsync(id)).GetProperty("version").GetInt32(),
            removedAt = at,
            reason,
        });

    /// <summary>Connects a system for some sites, and returns its key.</summary>
    protected async Task<string> ConnectAsync(string system = Building, string scope = "SendSamples", params Guid[] sites)
    {
        var issued = await Planner.PostAsync("integrations/connectors", new
        {
            name = $"System {system}",
            sourceSystem = system,
            scopes = new[] { scope },
            facilityIds = sites is { Length: > 0 } ? sites : [Organization.FacilityId],
            validDays = 365,
        });
        Assert.True(issued.Status == HttpStatusCode.Created, $"{issued.Status} {issued.Body}");
        return TextOf(issued.Body, "key")!;
    }

    /// <summary>Ends the open connection of a system, because a system has one at a time.</summary>
    protected async Task RevokeAsync(string system = Building)
    {
        var open = ItemsOf(await Planner.ReadAsync("integrations/connectors"))
            .Single(row => IsEmpty(row, "revokedAt") && TextOf(row, "sourceSystem") == system);
        var revoked = await Planner.PostAsync(
            $"integrations/connectors/{open.GetProperty("id").GetGuid()}/revoke",
            new { version = open.GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, revoked.Status);
    }

    protected static SampleBody SampleOf(
        string channel, DateTimeOffset at, decimal value, string unit = KilowattHour, string quality = "Good") =>
        new(channel, at, value, unit, quality);

    /// <summary>Sends samples the way a gateway does: with a key and without a session.</summary>
    protected async Task<Answer> PushAsync(string? key, IReadOnlyList<SampleBody> samples, string path = Samples)
    {
        using var client = Api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/{path}");
        if (key is not null)
        {
            request.Headers.Add("X-Integration-Key", key);
        }

        request.Content = JsonContent.Create(new { samples });
        return await OrganizationClient.AnswerAsync(client.SendAsync(request, Token));
    }

    /// <summary>Sends samples that all have to be taken.</summary>
    protected async Task StoreAsync(string key, params SampleBody[] samples)
    {
        var answer = await PushAsync(key, samples);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{answer.Status} {answer.Body}");
        Assert.True(answer.Body.GetProperty("stored").GetInt32() == samples.Length, answer.Body.ToString());
    }

    /// <summary>Stores one good value for each hour from a time on.</summary>
    protected Task StoreHourlyAsync(string key, string channel, DateTimeOffset start, params decimal[] values) =>
        StoreAsync(key, [.. values.Select((value, hour) => SampleOf(channel, start.AddHours(hour), value))]);

    protected Task<JsonElement> SeriesAsync(string subject, DateOnly from, DateOnly? to = null, string step = "Day") =>
        Planner.ReadAsync(SeriesPath(subject, from, to ?? from, step));

    protected static string SeriesPath(string subject, DateOnly from, DateOnly to, string step = "Day") =>
        $"{subject}/series?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&step={step}";

    protected Task<JsonElement> EnergyAsync(DateOnly from, DateOnly to, OrganizationClient? person = null) =>
        (person ?? Planner).ReadAsync($"energy?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}");

    /// <summary>A number of an answer. Null when nobody knows it.</summary>
    protected static decimal? NumberOf(JsonElement row, string name) =>
        IsEmpty(row, name) ? null : row.GetProperty(name).GetDecimal();

    protected static IReadOnlyList<JsonElement> PartsOf(JsonElement series) =>
        [.. series.GetProperty("parts").EnumerateArray()];

    /// <summary>What became of each sample of a batch, or why it was refused.</summary>
    protected static string?[] OutcomesOf(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{answer.Status} {answer.Body}");
        return [.. answer.Body.GetProperty("items").EnumerateArray().Select(row => TextOf(row, "reason") ?? TextOf(row, "outcome"))];
    }

    protected Task<long> CountSamplesAsync() => CountAsync("SELECT count(*) FROM org.samples WHERE tenant_id = $1");

    protected sealed record SampleBody(string Channel, DateTimeOffset ObservedAt, decimal Value, string Unit, string Quality);
}
