using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The trend of a channel and of its meter: what is known, and for how long nothing is known (I2-T, A25-T).</summary>
public sealed class SensorSeriesTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Main = "main";
    private const string Second = "second";
    private const int Hour = 3600;
    private const int HoursOfADay = 24;

    private DateOnly Yesterday => Today.AddDays(-1);

    [Fact]
    public async Task ACompleteDayKnowsAllItsUse()
    {
        var channel = await AddHourlyAsync(await AddEnergyMeterAsync(), Main);
        var day = Yesterday;
        await StoreHourlyAsync(await ConnectAsync(), Main, At(day, 0), Counting(100, HoursOfADay + 1));

        var series = await SeriesAsync($"channels/{channel}", day);

        Assert.Equal((24m, 0m, 0L, true), SumOf(series));
        Assert.Equal(KilowattHour, TextOf(series, "unit"));
        var part = Assert.Single(PartsOf(series));
        Assert.Equal((24m, 24, false), (NumberOf(part, "use"), part.GetProperty("good").GetInt32(), IsEstimated(part)));

        var hours = PartsOf(await SeriesAsync($"channels/{channel}", day, step: "Hour"));
        Assert.Equal(HoursOfADay, hours.Count);
        Assert.All(hours, hour => Assert.Equal(1m, NumberOf(hour, "use")));
    }

    [Fact]
    public async Task AGapIsNeverAUseOfZero()
    {
        var channel = await AddHourlyAsync(await AddEnergyMeterAsync(), Main);
        var key = await ConnectAsync();
        var day = Yesterday;
        await StoreHourlyAsync(key, Main, At(day, 0), Counting(100, 11));
        await StoreHourlyAsync(key, Main, At(day, 20 * 60), Counting(150, 5));

        Assert.Equal((14m, 40m, 10L * Hour, false), SumOf(await SeriesAsync($"channels/{channel}", day)));

        var hours = PartsOf(await SeriesAsync($"channels/{channel}", day, step: "Hour"));
        Assert.Equal(1m, NumberOf(hours[9], "use"));
        Assert.All(hours.Skip(10).Take(10), hour =>
        {
            Assert.Null(NumberOf(hour, "use"));
            Assert.Equal(Hour, hour.GetProperty("gapSeconds").GetInt32());
        });
        Assert.Equal(1m, NumberOf(hours[20], "use"));
    }

    [Fact]
    public async Task DaysWithoutValuesAreUnknown()
    {
        var channel = await AddHourlyAsync(await AddEnergyMeterAsync(), Main);
        var past = Today.AddDays(-10);

        Assert.Equal((null, 0m, 24L * Hour, false), SumOf(await SeriesAsync($"channels/{channel}", past)));

        // Tomorrow is no gap, but nobody knows it either.
        var tomorrow = await SeriesAsync($"channels/{channel}", Today.AddDays(1));
        Assert.Equal((null, 0m, 0L, false), SumOf(tomorrow));
        Assert.Null(NumberOf(Assert.Single(PartsOf(tomorrow)), "use"));
    }

    [Fact]
    public async Task ABadValueCountsForNothingAndAnUncertainOneIsNamed()
    {
        var channel = await AddHourlyAsync(await AddEnergyMeterAsync(), Main);
        var day = Yesterday;
        var key = await ConnectAsync();
        await StoreHourlyAsync(key, Main, At(day, 0), Counting(100, HoursOfADay + 1));
        await StoreAsync(
            key, SampleOf(Main, At(day, 90), 9999, quality: "Bad"), SampleOf(Main, At(day, 150), 102.5m, quality: "Uncertain"));

        var series = await SeriesAsync($"channels/{channel}", day);

        Assert.Equal((24m, 0m, 0L, true), SumOf(series));
        var part = Assert.Single(PartsOf(series));
        Assert.Equal(
            (24, 1, 1),
            (part.GetProperty("good").GetInt32(), part.GetProperty("uncertain").GetInt32(), part.GetProperty("bad").GetInt32()));
    }

    [Fact]
    public async Task ValuesOfAnotherUnitAreShownInTheUnitOfTheMeter()
    {
        var channel = await AddChannelAsync(
            ChannelOf(await AddEnergyMeterAsync(), Main, unit: "MWh", expected: Hour));
        var start = At(Yesterday, 0);
        await StoreAsync(
            await ConnectAsync(), SampleOf(Main, start, 1.5m, "MWh"), SampleOf(Main, start.AddHours(1), 1.75m, "MWh"));

        Assert.Equal(250m, SumOf(await SeriesAsync($"channels/{channel}", Yesterday)).Use);
    }

    [Fact]
    public async Task TheSameReadingFromTwoChannelsCountsOnce()
    {
        var meter = await AddEnergyMeterAsync();
        var first = await AddHourlyAsync(meter, Main);
        var second = await AddHourlyAsync(meter, Second);
        var key = await ConnectAsync();
        var start = Now;
        await SendToBothAsync(key, start, 100);
        await SendToBothAsync(key, start.AddHours(1), 101);

        // The other channel counts from here on, in the middle of two values.
        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(HttpStatusCode.OK, (await CountChannelAsync(second)).Status);
        await SendToBothAsync(key, start.AddHours(2), 102);
        await SendToBothAsync(key, start.AddHours(3), 103);
        var (from, to) = (DateOnly.FromDateTime(start.UtcDateTime), Today);

        var series = await SeriesAsync($"meters/{meter}", from, to);

        Assert.Equal((3m, 0m), (SumOf(series).Use, SumOf(series).UseInGaps));
        Assert.Equal(
            [first, second],
            series.GetProperty("sources").EnumerateArray().Select(row => row.GetProperty("channelId").GetGuid()));
        Assert.Equal(3m, SumOf(await SeriesAsync($"channels/{first}", from, to)).Use);
        var energy = await EnergyAsync(from, to);
        Assert.Equal(3m, NumberOf(Assert.Single(energy.GetProperty("facilities").EnumerateArray()), "use"));
        Assert.Equal(3m, NumberOf(Assert.Single(energy.GetProperty("assets").EnumerateArray()), "use"));
    }

    [Fact]
    public async Task ACounterThatWasReplacedGoesOnFromItsReset()
    {
        var meter = await AddEnergyMeterAsync();
        var channel = await AddHourlyAsync(meter, Main);
        var key = await ConnectAsync();
        var start = Now;
        await StoreAsync(key, SampleOf(Main, start, 500));
        await GoToAsync(start.AddHours(2));
        await StoreAsync(key, SampleOf(Main, start.AddHours(1), 510), SampleOf(Main, start.AddHours(2), 5));
        var (from, to) = (DateOnly.FromDateTime(start.UtcDateTime), Today.AddDays(1));

        // Without a reset nobody knows what the lower value means.
        var before = await SeriesAsync($"channels/{channel}", from, to);
        Assert.Equal(10m, SumOf(before).Use);
        Assert.Equal(1, PartsOf(before).Sum(part => part.GetProperty("lower").GetInt32()));

        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(meter, 2, at: start.AddMinutes(90))).Status);
        await GoToAsync(start.AddHours(3));
        await StoreAsync(key, SampleOf(Main, start.AddHours(3), 9));

        // 500 to 510, and 2 to 9.
        var after = await SeriesAsync($"channels/{channel}", from, to);
        Assert.Equal(17m, SumOf(after).Use);
        Assert.Equal(0, PartsOf(after).Sum(part => part.GetProperty("lower").GetInt32()));
    }

    [Fact]
    public async Task ACounterThatFellCountsForNothingOnALaterDayToo()
    {
        var channel = await AddHourlyAsync(await AddEnergyMeterAsync(), Main);
        var key = await ConnectAsync();
        var first = Yesterday.AddDays(-1);
        await StoreHourlyAsync(key, Main, At(first, 0), Counting(1000, 3));
        await StoreHourlyAsync(key, Main, At(first, 3 * 60), Counting(3, (2 * HoursOfADay) - 3));

        var both = await SeriesAsync($"channels/{channel}", first, Yesterday);
        var alone = await SeriesAsync($"channels/{channel}", Yesterday);

        Assert.Equal(2m, SumOf(both).Use);
        Assert.Null(SumOf(alone).Use);
        var part = Assert.Single(PartsOf(alone));
        Assert.Equal(HoursOfADay, part.GetProperty("lower").GetInt32());
        Assert.Equal(PartsOf(both)[1].GetRawText(), part.GetRawText());
    }

    [Fact]
    public async Task AValueUnderTheStartOfAnEarlierResetCountsForNothing()
    {
        var meter = await AddEnergyMeterAsync();
        var channel = await AddHourlyAsync(meter, Main);
        var key = await ConnectAsync();
        var start = Now;
        await StoreAsync(key, SampleOf(Main, start, 500));
        await GoToAsync(start.AddHours(2));
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(meter, 100, at: start.AddHours(1))).Status);
        await GoToAsync(start.AddDays(3));
        await StoreHourlyAsync(key, Main, At(Yesterday), 5, 6);

        var series = await SeriesAsync($"channels/{channel}", Yesterday);

        Assert.Null(SumOf(series).Use);
        Assert.Equal(2, Assert.Single(PartsOf(series)).GetProperty("lower").GetInt32());
    }

    [Fact]
    public async Task ReadingsByHandAreSharedOutOverTheirDays()
    {
        var meter = await AddEnergyMeterAsync();
        await AddChannelAsync(ManualOf(meter));
        var first = Today.AddDays(-2);
        await RecordAsync(meter, 100, At(first, 0), KilowattHour);
        await RecordAsync(meter, 148, At(Today, 0), KilowattHour);

        var parts = PartsOf(await SeriesAsync($"meters/{meter}", first, Yesterday));

        Assert.Equal([24m, 24m], parts.Select(part => NumberOf(part, "use")));
        Assert.All(parts, part => Assert.True(IsEstimated(part)));
    }

    [Fact]
    public async Task AMeasurementOfTheEnvironmentShowsItsMeanAndItsEnds()
    {
        var measurement = await AddMeasurementAsync();
        var channel = await AddChannelAsync(ChannelOf(measurement, Main, "Voltage", Volt, expected: Hour));
        var start = At(Yesterday, 0);
        await StoreAsync(
            await ConnectAsync(), SampleOf(Main, start, 230, Volt), SampleOf(Main, start.AddHours(1), 250, Volt),
            SampleOf(Main, start.AddHours(2), 243, Volt), SampleOf(Main, start.AddMinutes(150), 900, Volt, "Bad"));

        var series = await SeriesAsync($"channels/{channel}", Yesterday);

        Assert.Equal((null, 0m), (SumOf(series).Use, SumOf(series).UseInGaps));
        var part = Assert.Single(PartsOf(series));
        Assert.Equal(
            (null, 241m, 230m, 250m),
            (NumberOf(part, "use"), NumberOf(part, "average"), NumberOf(part, "lowest"), NumberOf(part, "highest")));
    }

    [Theory]
    [InlineData(3, 23)]
    [InlineData(10, 25)]
    public async Task ADayWithAChangeOfTheClockHasItsOwnNumberOfHours(int month, int hours)
    {
        var day = new DateOnly(Today.Year + 1, month, DateTime.DaysInMonth(Today.Year + 1, month));
        day = day.AddDays(-(int)day.DayOfWeek);
        await GoToAsync(At(day.AddDays(2)));
        var site = await Admin.PostAsync(
            "locations", new { kind = "Facility", code = "BER", name = "Berlin", timeZone = "Europe/Berlin" });
        var channel = await AddHourlyAsync(await AddFarMeterAsync(site.Id), Main);
        var start = TimeZoneInfo.ConvertTimeToUtc(
            day.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin"));
        await StoreHourlyAsync(await ConnectAsync(sites: site.Id), Main, start, Counting(0, hours + 1));

        var series = await SeriesAsync($"channels/{channel}", day);

        Assert.Equal(((decimal?)hours, 0m, 0L, true), SumOf(series));
        var parts = PartsOf(await SeriesAsync($"channels/{channel}", day, step: "Hour"));
        Assert.Equal(hours, parts.Count);
        Assert.All(parts, part => Assert.Equal(1m, NumberOf(part, "use")));
    }

    [Fact]
    public async Task ARangeHasAnOrderAndAnEnd()
    {
        var channel = $"channels/{await AddHourlyAsync(await AddEnergyMeterAsync(), Main)}";
        var day = Today;

        Assert.Equal("invalid", await RangeCodeAsync(SeriesPath(channel, day, day.AddDays(-1))));
        Assert.Equal("channel.range", await RangeCodeAsync(SeriesPath(channel, day.AddDays(-31), day, "Hour")));
        Assert.Equal("channel.range", await RangeCodeAsync(SeriesPath(channel, day.AddDays(-366), day)));
        Assert.Equal(
            "channel.range", await RangeCodeAsync($"energy?from={day.AddDays(-31):yyyy-MM-dd}&to={day:yyyy-MM-dd}"));
        Assert.Equal(366, PartsOf(await SeriesAsync(channel, day.AddDays(-365), day)).Count);
    }

    [Fact]
    public async Task OnlyPeopleOfTheSiteSeeASeriesAndAMeterWithoutAChannelHasNone()
    {
        var meter = await AddFarMeterAsync(await Admin.AddFacilityAsync("NORTH"));
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.GetAsync(SeriesPath($"meters/{meter}", Today, Today))).Status);
        var channel = await AddHourlyAsync(meter, Main);
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        Assert.Equal(HttpStatusCode.OK, (await Planner.GetAsync(SeriesPath($"meters/{meter}", Today, Today))).Status);
        foreach (var person in new[] { Technician, stranger })
        {
            Assert.Equal(
                HttpStatusCode.NotFound, (await person.GetAsync(SeriesPath($"meters/{meter}", Today, Today))).Status);
            Assert.Equal(
                HttpStatusCode.NotFound, (await person.GetAsync(SeriesPath($"channels/{channel}", Today, Today))).Status);
            Assert.Empty((await EnergyAsync(Today, Today, person)).GetProperty("facilities").EnumerateArray());
        }
    }

    [Fact]
    public async Task TheEnergyOfASiteLeavesOutWhatAnotherMeterCountsToo()
    {
        var second = await AddAssetAsync("P-2");
        await AddHourlyAsync(await AddEnergyMeterAsync(), Main);
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(second), "sub", expected: Hour, isSubmeter: true));
        await AddHourlyAsync(await AddFarMeterAsync(await Admin.AddFacilityAsync("NORTH")), "far");
        var key = await ConnectAsync();
        var day = Yesterday;
        await StoreHourlyAsync(key, Main, At(day, 0), Counting(0, HoursOfADay + 1));
        await StoreHourlyAsync(key, "sub", At(day, 0), Counting(1000, 11));

        var energy = await EnergyAsync(day, day);

        var sites = energy.GetProperty("facilities").EnumerateArray().ToDictionary(row => row.GetProperty("id").GetGuid());
        Assert.Equal(2, sites.Count);
        var near = sites[Organization.FacilityId];
        Assert.Equal((24m, true), (NumberOf(near, "use"), near.GetProperty("isComplete").GetBoolean()));
        var far = sites.Values.Single(row => row.GetProperty("id").GetGuid() != Organization.FacilityId);
        Assert.Equal((null, false), (NumberOf(far, "use"), far.GetProperty("isComplete").GetBoolean()));

        var sub = energy.GetProperty("assets").EnumerateArray().Single(row => row.GetProperty("isSubmeter").GetBoolean());
        Assert.Equal(second, sub.GetProperty("asset").GetProperty("id").GetGuid());
        Assert.Equal(
            (10m, 14L * Hour, false),
            (NumberOf(sub, "use"), sub.GetProperty("gapSeconds").GetInt64(), sub.GetProperty("isComplete").GetBoolean()));
    }

    private static decimal[] Counting(decimal first, int count) => [.. Enumerable.Range(0, count).Select(step => first + step)];

    private static (decimal? Use, decimal UseInGaps, long GapSeconds, bool IsComplete) SumOf(JsonElement series) => (
        NumberOf(series, "use"), series.GetProperty("useInGaps").GetDecimal(), series.GetProperty("gapSeconds").GetInt64(),
        series.GetProperty("isComplete").GetBoolean());

    private static bool IsEstimated(JsonElement part) => part.GetProperty("isEstimated").GetBoolean();

    private Task<Guid> AddHourlyAsync(Guid meter, string key) => AddChannelAsync(ChannelOf(meter, key, expected: Hour));

    private async Task SendToBothAsync(string key, DateTimeOffset at, decimal value)
    {
        Api.Clock.Advance(at - Now);
        await StoreAsync(key, SampleOf(Main, at, value), SampleOf(Second, at, value));
    }

    private async Task<string?> RangeCodeAsync(string path) => CodeOf(await Planner.GetAsync(path), "to");
}
