using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class MeasurementListTests(DatabaseFixture database) : MeasurementTestBase(database)
{
    [Fact]
    public async Task TheListFindsMeasurementsByEveryFilter()
    {
        var site = await Admin.AddFacilityAsync("NORTH");
        var team = (await Admin.PostAsync("teams", new { facilityId = site, name = "North" })).Id;
        var asset = await AddAssetAsync("FAN-7", site);
        var room = (await Admin.PostAsync("locations", new
        {
            parentId = Organization.FacilityId,
            kind = "Building",
            code = "ROOM",
            name = "Electrical room",
        })).Id;
        var good = await AddLimitedAsync();
        var terms = VoltageTerms(Now.AddDays(-1));
        var late = await AddMeasurementAsync(
            terms with { Reading = terms.Reading with { ReadingTeamId = team } }, "Pressure", asset);
        var inside = await AddMeasurementAsync(kind: "Temperature", location: room);
        await MeasureAsync(good, 251);
        var from = Now.UtcDateTime.AddMinutes(-1).ToString("O");
        var until = Now.UtcDateTime.AddMinutes(1).ToString("O");

        await AssertFoundAsync("alarm=true", good);
        await AssertFoundAsync("alarm=false", late, inside);
        await AssertFoundAsync("overdue=true", late);
        await AssertFoundAsync("kind=Pressure", late);
        await AssertFoundAsync($"teamId={team}", late);
        await AssertFoundAsync($"facilityId={site}", late);
        await AssertFoundAsync($"assetId={Pump}", good);
        await AssertFoundAsync($"locationId={room}", inside);
        await AssertFoundAsync("search=electrical", inside);
        await AssertFoundAsync("search=fan-7", late);
        await AssertFoundAsync($"readFrom={from}&readTo={until}", good);
        await AssertFoundAsync($"readFrom={until}");
        await AssertFoundAsync("", late, good, inside);
        Assert.Equal(
            ["Pressure", "Temperature", "Voltage"],
            (await Planner.ReadAsync("measurements/kinds")).EnumerateArray().Select(kind => kind.GetString()));
    }

    [Fact]
    public async Task TheSeriesShowsWhatWasOutsideAndLeadsToTheAlarm()
    {
        var measurement = await AddLimitedAsync();
        foreach (var value in new[] { 230m, 251m, 252m, 240m })
        {
            await MeasureAsync(measurement, value);
        }

        var series = await Technician.ReadAsync($"measurements/{measurement}/series");

        var points = series.GetProperty("points").EnumerateArray().ToList();
        var alarm = Assert.Single(series.GetProperty("alarms").EnumerateArray()).GetProperty("id").GetGuid();
        Assert.Equal([230m, 251m, 252m, 240m], points.Select(point => point.GetProperty("value").GetDecimal()));
        Assert.Equal([false, true, true, false], points.Select(point => point.GetProperty("isOutside").GetBoolean()));
        Assert.Equal(
            [null, alarm, alarm, null],
            points.Select(point => IsEmpty(point, "alarmId") ? (Guid?)null : point.GetProperty("alarmId").GetGuid()));
        Assert.Equal(Volt, TextOf(series, "unit"));
        Assert.Single(series.GetProperty("limits").EnumerateArray());
        Assert.False(series.GetProperty("isCut").GetBoolean());
    }

    [Fact]
    public async Task ASeriesWithTooManyLimitsKeepsTheNewestPartWithTheLimitOfEveryPoint()
    {
        const int Copies = 201;
        const int Most = 200;
        var measurement = await AddLimitedAsync();
        var start = Now;
        await Organization.ExecuteAsync(
            "INSERT INTO org.measurement_limits SELECT copy.* FROM org.measurement_limits source "
            + "CROSS JOIN generate_series(1, $2) number CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object("
            + "'id', gen_random_uuid(), 'number', source.number + number, "
            + "'valid_from', source.valid_from + number * interval '1 minute')) copy WHERE source.meter_id = $1",
            measurement, Copies);
        await GoToAsync(start.AddMinutes(Copies + 60));
        await MeasureAsync(measurement, 230, start.AddSeconds(90));
        await MeasureAsync(measurement, 251);

        var series = await Planner.ReadAsync($"measurements/{measurement}/series");

        Assert.True(series.GetProperty("isCut").GetBoolean());
        var limits = series.GetProperty("limits").EnumerateArray().ToList();
        Assert.Equal(Most, limits.Count);
        var point = Assert.Single(series.GetProperty("points").EnumerateArray());
        Assert.Equal(251, point.GetProperty("value").GetDecimal());
        Assert.True(point.GetProperty("isOutside").GetBoolean());

        // A shorter period keeps the version that counted at its beginning.
        var from = start.AddMinutes(Copies + 30).UtcDateTime.ToString("O");
        var late = await Planner.ReadAsync($"measurements/{measurement}/series?from={from}");
        Assert.False(late.GetProperty("isCut").GetBoolean());
        Assert.Equal(
            limits[^1].GetProperty("id").GetGuid(),
            Assert.Single(late.GetProperty("limits").EnumerateArray()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ATimeWithoutReadingsIsEmptyAndNotZero()
    {
        var measurement = await AddLimitedAsync();
        await MeasureAsync(measurement, 230);
        var from = Now.UtcDateTime.AddDays(-20).ToString("O");
        var until = Now.UtcDateTime.AddDays(-10).ToString("O");

        var series = await Planner.ReadAsync($"measurements/{measurement}/series?from={from}&to={until}");
        var turned = await Planner.GetAsync($"measurements/{measurement}/series?from={until}&to={from}");

        Assert.Empty(series.GetProperty("points").EnumerateArray());
        Assert.Equal("measurement.period_order", CodeOf(turned, "to"));
        Assert.Equal(
            JsonValueKind.Null,
            MeasurementOf(await ReadMeasurementAsync(await AddMeasurementAsync())).GetProperty("present").ValueKind);
    }

    [Fact]
    public async Task AValueKeepsItsUnitAndItsPrecision()
    {
        var measurement = await AddMeasurementAsync();

        Assert.Equal("measurement.value_precision", CodeOf(await SendAsync(measurement, 230.15m), "value"));
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "meter.unit_mismatch"),
            (await SendAsync(measurement, 230, unit: "kV")).Refusal);
        await MeasureAsync(measurement, -230.1m);
    }

    [Fact]
    public async Task AMeasurementStandsAtExactlyOnePlace()
    {
        var both = new { assetId = Pump, locationId = Organization.FacilityId, kind = Voltage, unit = Volt, terms = VoltageTerms() };
        var none = new { kind = Voltage, unit = Volt, terms = VoltageTerms() with { Decimals = 5 } };

        Assert.Equal("measurement.one_place", CodeOf(await Planner.PostAsync("measurements", both), "assetId"));
        Assert.Equal("measurement.decimals_range", CodeOf(await Planner.PostAsync("measurements", none), "decimals"));
    }

    [Fact]
    public async Task AMeasurementOutOfUseTakesNoReadingAndNoLimit()
    {
        var outOfUse = (HttpStatusCode.Conflict, "measurement.out_of_use");
        var measurement = await AddMeasurementAsync();
        var changed = await Planner.PutAsync(
            $"measurements/{measurement}", new { version = 1, isActive = false, terms = VoltageTerms() });
        Assert.True(changed.Status == HttpStatusCode.OK, $"{changed.Status} {changed.Body}");

        Assert.Equal(outOfUse, (await SendAsync(measurement, 230)).Refusal);
        Assert.Equal(outOfUse, (await Planner.PostAsync($"measurements/{measurement}/limits", Above(1))).Refusal);
    }

    [Fact]
    public async Task AReadingNamesOnlyWorkOfItsMeasurement()
    {
        var measurement = await AddMeasurementAsync();
        var other = await AddLimitedAsync();
        await MeasureAsync(other, 251);
        var work = WorkOf(Assert.Single(await AlarmsAsync(other)));

        var refused = await SendAsync(measurement, 230, work: work);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "measurement.wrong_work"), refused.Refusal);
    }

    [Fact]
    public async Task OtherSitesAndRequestersSeeNothing()
    {
        var site = await Admin.AddFacilityAsync("NORTH");
        var team = (await Admin.PostAsync("teams", new { facilityId = site, name = "North" })).Id;
        var terms = VoltageTerms();
        var there = await AddMeasurementAsync(
            terms with { Reading = terms.Reading with { ReadingTeamId = team } }, asset: await AddAssetAsync("P-2", site));
        var requester = (await SignInAsync("asks", Role.Requester)).Client;

        Assert.Empty(ItemsOf(await Technician.ReadAsync("measurements")));
        Assert.Empty((await Technician.ReadAsync("measurements/kinds")).EnumerateArray());
        foreach (var part in new[] { "", "/readings", "/limits", "/alarms", "/series" })
        {
            Assert.Equal(NotFound, (await Technician.GetAsync($"measurements/{there}{part}")).Refusal);
            Assert.Equal(
                (HttpStatusCode.Forbidden, "auth.forbidden"),
                (await requester.GetAsync($"measurements/{there}{part}")).Refusal);
        }
    }

    private async Task AssertFoundAsync(string filter, params Guid[] expected)
    {
        var found = ItemsOf(await Planner.ReadAsync($"measurements?{filter}")).Select(row => row.GetProperty("id").GetGuid());
        Assert.True(expected.Order().SequenceEqual(found.Order()), filter);
    }
}
