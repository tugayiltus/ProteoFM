using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Samples go after a time and their sums stay longer. Runs alone, because the sweep takes the channels of every
/// organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class SampleSweepTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Main = "main";
    private const int KeptDays = 3;
    private const int KeptSumsDays = 20;

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Telemetry:KeepSamplesDays"] = $"{KeptDays}",
        ["Telemetry:KeepSumsDays"] = $"{KeptSumsDays}",
        ["Telemetry:OldestSampleDays"] = "2",
    };

    [Fact]
    public async Task ASeriesSaysTheSameWhenItsSamplesAreGone()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var day = Today.AddDays(-1);
        var key = await ConnectAsync();

        // Every five minutes for two hours, then a gap of three hours, a value under the last one, and a bad one.
        await StoreAsync(key, [.. Enumerable.Range(0, 24).Select(step => SampleOf(Main, At(day, step * 5), 100 + step))]);
        await StoreAsync(
            key, SampleOf(Main, At(day, 295), 150), SampleOf(Main, At(day, 300), 149), SampleOf(Main, At(day, 302), 151),
            SampleOf(Main, At(day, 303), 9999, quality: "Bad"), SampleOf(Main, At(day, 304), 152, quality: "Uncertain"));
        await GoToAsync(At(day.AddDays(KeptDays)));
        await SweepAsync();
        Assert.Equal(29, await CountSamplesAsync());
        var hours = await PartsTextAsync(channel, day, "Hour");
        var days = await PartsTextAsync(channel, day, "Day");

        await GoToAsync(At(day.AddDays(KeptDays + 1)));
        await SweepAsync();

        Assert.Equal(0, await CountSamplesAsync());
        Assert.Equal(hours, await PartsTextAsync(channel, day, "Hour"));
        Assert.Equal(days, await PartsTextAsync(channel, day, "Day"));

        // Another run finds nothing more to do.
        var sums = await CountSumsAsync();
        await SweepAsync();
        Assert.Equal(sums, await CountSumsAsync());
    }

    [Fact]
    public async Task SumsKnowAResetOfTheCounter()
    {
        var meter = await AddEnergyMeterAsync();
        var channel = await AddChannelAsync(ChannelOf(meter, Main));
        var start = Now;
        var day = Today;
        var key = await ConnectAsync();
        await StoreAsync(key, SampleOf(Main, start, 500));
        await GoToAsync(start.AddMinutes(20));
        await StoreAsync(key, SampleOf(Main, start.AddMinutes(10), 510));
        Assert.Equal(HttpStatusCode.OK, (await ResetAsync(meter, 2, at: start.AddMinutes(12))).Status);
        await StoreAsync(key, SampleOf(Main, start.AddMinutes(15), 5), SampleOf(Main, start.AddMinutes(20), 9));
        await GoToAsync(start.AddDays(KeptDays + 2));
        var before = await SeriesAsync($"channels/{channel}", day, day.AddDays(1));

        await SweepAsync();

        Assert.Equal(0, await CountSamplesAsync());
        var after = await SeriesAsync($"channels/{channel}", day, day.AddDays(1));
        Assert.Equal(17m, NumberOf(before, "use"));
        Assert.Equal(before.GetProperty("parts").GetRawText(), after.GetProperty("parts").GetRawText());
    }

    [Fact]
    public async Task SumsOfADayKnowThatTheCounterFellOnAnEarlierOne()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var first = Today.AddDays(-1);
        var second = first.AddDays(1);
        var key = await ConnectAsync();
        await StoreAsync(
            key, SampleOf(Main, At(first, 0), 1000), SampleOf(Main, At(first, 10), 1010), SampleOf(Main, At(first, 20), 3));
        await GoToAsync(At(second.AddDays(1)));
        await StoreAsync(key, SampleOf(Main, At(second, 600), 5), SampleOf(Main, At(second, 610), 8));
        var before = await PartsTextAsync(channel, second, "Day");
        await GoToAsync(At(second.AddDays(KeptDays + 1)));

        // A run sums one day of a channel.
        await SweepAsync();
        await SweepAsync();

        Assert.Equal(0, await CountSamplesAsync());
        Assert.Equal(before, await PartsTextAsync(channel, second, "Day"));
        var series = await SeriesAsync($"channels/{channel}", second);
        Assert.Null(NumberOf(series, "use"));
        Assert.Equal(2, Assert.Single(PartsOf(series)).GetProperty("lower").GetInt32());
        Assert.Equal(10m, NumberOf(await SeriesAsync($"channels/{channel}", first, second), "use"));
    }

    [Theory]
    [InlineData("Good")]
    [InlineData("Bad")]
    public async Task AChannelWhoseSamplesAreSummedIsSilentAndNotWithoutASample(string quality)
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var sent = Now;
        await StoreAsync(await ConnectAsync(), SampleOf(Main, sent, 1, quality: quality));
        await GoToAsync(sent.AddDays(KeptDays + 2));

        await SweepAsync();

        Assert.Equal(0, await CountSamplesAsync());
        var connection = await Planner.ReadAsync($"channels/{channel}/connection");
        Assert.Equal("Silent", TextOf(connection, "state"));
        Assert.Equal(sent, connection.GetProperty("lastSampleAt").GetDateTimeOffset(), TimeSpan.FromMinutes(15));
    }

    [Fact]
    public async Task SumsGoAfterTheirOwnTime()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var day = Today;
        await StoreAsync(await ConnectAsync(), SampleOf(Main, Now, 1));
        await GoToAsync(At(day.AddDays(KeptSumsDays)));
        await SweepAsync();
        Assert.Equal((0L, 1L), (await CountSamplesAsync(), await CountSumsAsync()));

        await GoToAsync(At(day.AddDays(KeptSumsDays + 1)));
        await SweepAsync();

        Assert.Equal(0, await CountSumsAsync());
    }

    [Fact]
    public async Task TwoWorkersSumADayOnce()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var start = Now;
        await StoreAsync(await ConnectAsync(), SampleOf(Main, start.AddMinutes(-20), 1), SampleOf(Main, start, 4));
        await GoToAsync(start.AddDays(KeptDays + 2));

        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();

        Assert.Equal(0, await CountSamplesAsync());
        Assert.Equal(
            3m, NumberOf(await SeriesAsync($"channels/{channel}", DayOf(start.AddMinutes(-20)), DayOf(start)), "use"));
    }

    private static DateOnly DayOf(DateTimeOffset time) => DateOnly.FromDateTime(time.UtcDateTime);

    private async Task SweepAsync()
    {
        await using var worker = CreateWorker();
        await worker.GetRequiredService<SampleSweep>().RunAsync(Token);
    }

    private async Task<string> PartsTextAsync(Guid channel, DateOnly day, string step)
    {
        var series = await SeriesAsync($"channels/{channel}", day, step: step);
        return $"{NumberOf(series, "use")} {series.GetProperty("parts").GetRawText()}";
    }

    private Task<long> CountSumsAsync() => CountAsync("SELECT count(*) FROM org.sample_sums WHERE tenant_id = $1");
}
