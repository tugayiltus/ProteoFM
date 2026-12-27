using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class MeterReadingTests(DatabaseFixture database) : MeterTestBase(database)
{
    [Fact]
    public async Task ALateReadingGoesIntoTheHistoryAndTheCounterStays()
    {
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 100, Now.AddDays(-10));
        await RecordAsync(meter, 300, Now.AddDays(-1));
        var next = MeterOf(await ReadMeterAsync(meter)).GetProperty("nextReadingAt").GetDateTimeOffset();

        await RecordAsync(meter, 200, Now.AddDays(-5));

        Assert.Equal(300, await PresentAsync(meter));
        Assert.Equal(next, MeterOf(await ReadMeterAsync(meter)).GetProperty("nextReadingAt").GetDateTimeOffset());
        Assert.Equal(
            [300m, 200m, 100m], (await HistoryAsync(meter)).Select(row => row.GetProperty("value").GetDecimal()));
    }

    [Fact]
    public async Task AnotherUnitIsRefused()
    {
        var meter = await AddMeterAsync();

        var refused = await ReadingAsync(meter, 10, unit: "km");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "meter.unit_mismatch"), refused.Refusal);
        Assert.Equal(["unit"], refused.Fields);
        Assert.Empty(await HistoryAsync(meter));
    }

    [Fact]
    public async Task ACounterThatFallsIsRefusedAlsoWhenTheReadingIsLate()
    {
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 100, Now.AddDays(-10));
        await RecordAsync(meter, 300, Now.AddDays(-1));

        Assert.Equal("meter.counter_order", CodeOf(await ReadingAsync(meter, 299), "value"));
        Assert.Equal("meter.counter_order", CodeOf(await ReadingAsync(meter, 301, Now.AddDays(-5)), "value"));
        Assert.Equal("meter.counter_order", CodeOf(await ReadingAsync(meter, 99, Now.AddDays(-5)), "value"));
        Assert.Equal(300, await PresentAsync(meter));
    }

    [Fact]
    public async Task AGaugeRisesAndFalls()
    {
        var meter = await AddMeterAsync("Gauge", Celsius);
        await RecordAsync(meter, 21.5m, Now.AddHours(-2), Celsius);
        await RecordAsync(meter, -3.25m, Now.AddHours(-1), Celsius);

        Assert.Equal(-3.25m, await PresentAsync(meter));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "meter.counter_only"), (await ResetAsync(meter, 0)).Refusal);
    }

    [Fact]
    public async Task AReadingSetsWhenTheNextOneIsDue()
    {
        var meter = await AddMeterAsync();
        var read = Now.AddDays(-2);

        var saved = MeterOf(await RecordAsync(meter, 5, read));

        Assert.Equal(
            read.AddDays(Interval), saved.GetProperty("nextReadingAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        Assert.False(saved.GetProperty("isOverdue").GetBoolean());
    }

    [Fact]
    public async Task TheSameRequestTwiceCountsOnce()
    {
        var meter = await AddMeterAsync();
        var at = Now.AddHours(-1);

        Assert.Equal(HttpStatusCode.OK, (await ReadingAsync(meter, 7, at, key: "reading-1")).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"), (await ReadingAsync(meter, 7, at, key: "reading-1")).Refusal);

        Assert.Single(await HistoryAsync(meter));
    }

    [Fact]
    public async Task WrongValuesAreRefusedByField()
    {
        var meter = await AddMeterAsync();

        Assert.Equal("meter.value_range", CodeOf(await ReadingAsync(meter, -1), "value"));
        Assert.Equal("meter.value_range", CodeOf(await ReadingAsync(meter, 1.00001m), "value"));
        Assert.Equal("meter.observed_future", CodeOf(await ReadingAsync(meter, 1, Now.AddMinutes(5)), "observedAt"));
        var foreign = await ReadingAsync(meter, 1, work: await CreateWorkAsync());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "meter.wrong_work"), foreign.Refusal);
    }

    [Fact]
    public async Task ACorrectionNeedsAReasonAndTheWrongValueStaysInTheHistory()
    {
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 910, Now.AddDays(-1));
        var wrong = (await HistoryAsync(meter))[0].GetProperty("id").GetGuid();

        Assert.Equal("required", CodeOf(await CorrectAsync(meter, wrong, 190, " "), "reason"));
        Assert.Equal(HttpStatusCode.OK, (await CorrectAsync(meter, wrong, 190)).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "meter.already_corrected"), (await CorrectAsync(meter, wrong, 200)).Refusal);

        Assert.Equal(190, await PresentAsync(meter));
        var lines = await HistoryAsync(meter);
        Assert.Equal(2, lines.Count);
        var (right, old) = (lines[0], lines[1]);
        Assert.Equal("Two digits were swapped.", TextOf(right, "reason"));
        Assert.Equal(wrong, right.GetProperty("correctsId").GetGuid());
        Assert.Equal(right.GetProperty("id").GetGuid(), old.GetProperty("correctedById").GetGuid());
        Assert.Equal(910, old.GetProperty("value").GetDecimal());

        // The wrong value does not stand in the way of a smaller one any more.
        await RecordAsync(meter, 195);
    }

    [Fact]
    public async Task AResetNeedsAReasonAndStaysInTheHistory()
    {
        var meter = await AddMeterAsync();
        Assert.Equal((HttpStatusCode.Conflict, "meter.nothing_to_reset"), (await ResetAsync(meter, 0)).Refusal);
        await RecordAsync(meter, 900, Now.AddDays(-2));

        Assert.Equal("required", CodeOf(await ResetAsync(meter, 0, " "), "reason"));
        Assert.Equal("meter.reset_late", CodeOf(await ResetAsync(meter, 0, at: Now.AddDays(-3)), "observedAt"));
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(meter, 5, at: Now.AddDays(-1))).Status);

        Assert.Equal(5, await PresentAsync(meter));
        Assert.Equal("meter.counter_order", CodeOf(await ReadingAsync(meter, 4), "value"));
        await RecordAsync(meter, 6);

        // A late reading from before the reset belongs to the old counter.
        await RecordAsync(meter, 950, Now.AddDays(-1.5));
        Assert.Equal(6, await PresentAsync(meter));
        var reset = Assert.Single(await HistoryAsync(meter), row => TextOf(row, "kind") == "Reset");
        Assert.Equal("A new counter.", TextOf(reset, "reason"));
    }

    [Fact]
    public async Task NobodyChangesTheHistoryInTheDatabase()
    {
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 10);

        await using var connection = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var command = new Npgsql.NpgsqlCommand(
            """
            SELECT bool_or(has_any_column_privilege(role, 'org.meter_readings', 'UPDATE')
                OR has_table_privilege(role, 'org.meter_readings', 'DELETE'))
            FROM unnest(ARRAY['proteofm_api', 'proteofm_worker']) AS role
            """, connection);

        Assert.False((bool)(await command.ExecuteScalarAsync(Token))!);
    }

    [Fact]
    public async Task AResetInTheMinuteOfTheLastReadingCounts()
    {
        // A form names no seconds.
        var minute = new DateTimeOffset(Now.UtcDateTime.Date, TimeSpan.Zero).AddHours(-2);
        var meter = await AddMeterAsync();
        await RecordAsync(meter, 900, minute.AddSeconds(40));

        var early = await ResetAsync(meter, 0, at: minute.AddMinutes(-1));
        Assert.Equal("meter.reset_late", CodeOf(early, "observedAt"));
        Assert.Equal("meter.reset_late", CodeOf(await ResetAsync(meter, 0, at: minute.AddSeconds(20)), "observedAt"));

        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(meter, 0, at: minute)).Status);
        Assert.Equal(0, await PresentAsync(meter));
        Assert.All(await HistoryAsync(meter), line => Assert.Equal(
            minute.AddSeconds(40), line.GetProperty("observedAt").GetDateTimeOffset()));
    }
}
