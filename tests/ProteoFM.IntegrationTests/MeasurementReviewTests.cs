using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Meters;

namespace ProteoFM.IntegrationTests;

public sealed class MeasurementReviewTests(DatabaseFixture database) : MeasurementTestBase(database)
{
    private static readonly (HttpStatusCode, string) NotWaiting = (HttpStatusCode.Conflict, "measurement.not_waiting");

    private readonly EndedCalibration calibration = new();

    protected override IReadOnlyList<IDeviceCheck> DeviceChecks => [calibration];

    [Theory]
    [InlineData("operating_status = 'Faulty'")]
    [InlineData("operating_status = 'Down'")]
    [InlineData("is_active = false")]
    public async Task AReadingOfAnInvalidDeviceWaitsAndOpensNoAlarm(string change)
    {
        var (measurement, device) = await AddWithDeviceAsync();
        await SpoilAsync(device, change);

        var recorded = await MeasureAsync(measurement, 251);

        Assert.Equal("DeviceOutOfUse", TextOf(recorded, "reviewReason"));
        await AssertWaitsAsync(measurement, ReadingOf(recorded));
    }

    [Fact]
    public async Task AReadingAfterTheEndOfTheCalibrationWaits()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        calibration.EndedFor = device;

        var recorded = await MeasureAsync(measurement, 251);

        Assert.Equal("CalibrationEnded", TextOf(recorded, "reviewReason"));
        await AssertWaitsAsync(measurement, ReadingOf(recorded));
    }

    [Fact]
    public async Task AnAcceptedReadingOpensTheAlarmOnce()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        await SpoilAsync(device);
        var reading = ReadingOf(await MeasureAsync(measurement, 251));

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(measurement, reading, isAccepted: true)).Status);
        Assert.Equal(NotWaiting, (await DecideAsync(measurement, reading, isAccepted: false)).Refusal);

        Assert.Equal(reading, Assert.Single(await AlarmsAsync(measurement)).GetProperty("readingId").GetGuid());
        Assert.Equal(1, await CountWorkAsync());
        Assert.Empty(await ReadingsAsync(measurement, waiting: true));
        var review = Assert.Single(await ReadingsAsync(measurement)).GetProperty("review");
        Assert.True(review.GetProperty("isAccepted").GetBoolean());
        Assert.Equal("Compared with another device.", TextOf(review, "reason"));
    }

    [Fact]
    public async Task ARefusedReadingStaysInTheHistoryAndNeverCounts()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        await SpoilAsync(device);
        var reading = ReadingOf(await MeasureAsync(measurement, 251));

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(measurement, reading, isAccepted: false)).Status);

        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());
        var item = MeasurementOf(await ReadMeasurementAsync(measurement));
        Assert.True(IsEmpty(item, "present"));
        Assert.Equal(0, item.GetProperty("waitingReadings").GetInt32());
        Assert.Single(await ReadingsAsync(measurement));
    }

    [Fact]
    public async Task AReadingThatIsAcceptedTooLateChangesNoAlarm()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        await SpoilAsync(device);
        var reading = ReadingOf(await MeasureAsync(measurement, 251));
        await SpoilAsync(device, "operating_status = 'Running'");
        await MeasureAsync(measurement, 230);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(measurement, reading, isAccepted: true)).Status);

        Assert.Empty(await AlarmsAsync(measurement));
    }

    [Fact]
    public async Task ABadReadingThatWaitedLongerThanTheIntervalStillOpensTheAlarm()
    {
        var (measurement, device) = await AddWithDeviceAsync(intervalDays: 1);
        await SpoilAsync(device);
        var reading = ReadingOf(await MeasureAsync(measurement, 251));
        await GoToAsync(Now.AddHours(25));

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(measurement, reading, isAccepted: true)).Status);

        Assert.True(IsOpen(Assert.Single(await AlarmsAsync(measurement))));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task AGoodReadingThatWaitedLongerThanTheIntervalStillEndsTheAlarm()
    {
        var (measurement, device) = await AddWithDeviceAsync(intervalDays: 1);
        await MeasureAsync(measurement, 251);
        await SpoilAsync(device);
        var reading = ReadingOf(await MeasureAsync(measurement, 230));
        await GoToAsync(Now.AddHours(25));
        Assert.True(IsOpen(Assert.Single(await AlarmsAsync(measurement))));

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(measurement, reading, isAccepted: true)).Status);

        Assert.False(IsOpen(Assert.Single(await AlarmsAsync(measurement))));
    }

    [Fact]
    public async Task AnOldSampleThatIsAcceptedOpensNoAlarm()
    {
        var (measurement, device) = await AddWithDeviceAsync(intervalDays: 1);
        var start = Now;
        await SpoilAsync(device);
        await GoToAsync(start.AddDays(3));
        var reading = ReadingOf(await MeasureAsync(measurement, 251, start.AddDays(1)));

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(measurement, reading, isAccepted: true)).Status);

        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());
    }

    [Fact]
    public async Task ThePolicyOfAMeasurementCanTrustEveryDevice()
    {
        var device = await AddAssetAsync("VM-1");
        var measurement = await AddLimitedAsync(VoltageTerms(device: device) with { ReviewsInvalidDevice = false });
        await SpoilAsync(device);
        calibration.EndedFor = device;

        await MeasureAsync(measurement, 251);

        Assert.Single(await AlarmsAsync(measurement));
    }

    [Fact]
    public async Task OnlyAPlannerDecidesAndGivesAReason()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        await SpoilAsync(device);
        var waiting = ReadingOf(await MeasureAsync(measurement, 251));
        await SpoilAsync(device, "operating_status = 'Running'");
        var counted = ReadingOf(await MeasureAsync(measurement, 230));

        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await DecideAsync(measurement, waiting, isAccepted: true, Technician)).Refusal);
        Assert.Equal("required", CodeOf(await DecideAsync(measurement, waiting, isAccepted: true, reason: " "), "reason"));
        Assert.Equal(NotWaiting, (await DecideAsync(measurement, counted, isAccepted: true)).Refusal);
        Assert.Equal(NotFound, (await DecideAsync(measurement, Guid.NewGuid(), isAccepted: true)).Refusal);
    }

    [Fact]
    public async Task APlannerWhoDoesNotSeeTheDeviceKeepsItWhenSaving()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        await MoveAssetAsync(device, await Admin.AddFacilityAsync("NORTH"));
        var local = (await SignInAsync("plans", Role.Planner)).Client;
        var seen = await local.ReadAsync($"measurements/{measurement}");
        Assert.True(IsEmpty(seen, "device"));

        await SaveWithoutDeviceAsync(local, measurement, seen);

        var kept = await ReadMeasurementAsync(measurement);
        Assert.Equal(device, kept.GetProperty("device").GetProperty("id").GetGuid());

        // Whoever sees the device can take it away.
        await SaveWithoutDeviceAsync(Planner, measurement, kept);
        Assert.True(IsEmpty(await ReadMeasurementAsync(measurement), "device"));
    }

    private async Task SaveWithoutDeviceAsync(OrganizationClient person, Guid measurement, JsonElement seen)
    {
        var saved = await person.PutAsync(
            $"measurements/{measurement}",
            new { version = seen.GetProperty("version").GetInt32(), isActive = true, terms = VoltageTerms() });
        Assert.True(saved.Status == HttpStatusCode.OK, $"{saved.Status} {saved.Body}");
    }

    private async Task<(Guid Measurement, Guid Device)> AddWithDeviceAsync(int intervalDays = Interval)
    {
        var device = await AddAssetAsync("VM-1");
        var terms = VoltageTerms(device: device);
        return (await AddLimitedAsync(terms with { Reading = terms.Reading with { IntervalDays = intervalDays } }), device);
    }

    private async Task SpoilAsync(Guid device, string change = "operating_status = 'Faulty'") =>
        await Organization.ExecuteAsync($"UPDATE org.assets SET {change} WHERE id = $1", device);

    private Task<Answer> DecideAsync(
        Guid measurement, Guid reading, bool isAccepted, OrganizationClient? person = null,
        string reason = "Compared with another device.") => (person ?? Planner).PostAsync(
            $"measurements/{measurement}/readings/{reading}/review", new { isAccepted, reason });

    private async Task AssertWaitsAsync(Guid measurement, Guid reading)
    {
        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());
        Assert.Equal(
            reading, Assert.Single(await ReadingsAsync(measurement, waiting: true)).GetProperty("id").GetGuid());
        var item = MeasurementOf(await ReadMeasurementAsync(measurement));
        Assert.True(IsEmpty(item, "present"));
        Assert.Equal(1, item.GetProperty("waitingReadings").GetInt32());
    }

    /// <summary>Stands in for the calibrations, which are another part of the product.</summary>
    private sealed class EndedCalibration : IDeviceCheck
    {
        public Guid? EndedFor { get; set; }

        public Task<ReviewReason?> FindReasonAsync(
            Guid deviceId, DateTimeOffset observedAt, CancellationToken cancellationToken) =>
            Task.FromResult<ReviewReason?>(deviceId == EndedFor ? ReviewReason.CalibrationEnded : null);
    }
}
