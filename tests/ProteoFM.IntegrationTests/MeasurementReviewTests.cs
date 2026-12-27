using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;

namespace ProteoFM.IntegrationTests;

public sealed class MeasurementReviewTests(DatabaseFixture database) : MeasurementTestBase(database)
{
    private static readonly (HttpStatusCode, string) NotWaiting = (HttpStatusCode.Conflict, "measurement.not_waiting");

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
        await CalibrateByAsync(device, Today.AddDays(-2));

        var recorded = await MeasureAsync(measurement, 251);

        Assert.Equal("CalibrationEnded", TextOf(recorded, "reviewReason"));
        await AssertWaitsAsync(measurement, ReadingOf(recorded));
    }

    [Fact]
    public async Task TheCalibrationHoldsUntilTheEndOfItsLastDayAtTheSite()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        var last = Today.AddDays(-3);
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'Europe/Istanbul' WHERE tenant_id = $1", Organization.Id);
        await CalibrateByAsync(device, last);

        // The site is three hours ahead of UTC, so its day ends at 21:00.
        Assert.True(IsEmpty(await MeasureAsync(measurement, 240, At(last, 20 * 60)), "reviewReason"));
        Assert.Equal(
            "CalibrationEnded", TextOf(await MeasureAsync(measurement, 241, At(last, 22 * 60)), "reviewReason"));
    }

    [Fact]
    public async Task OnlyACalibrationThatPassedEndsTheWaitingAndNotForReadingsBeforeIt()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        var control = await CalibrateByAsync(device, Today.AddDays(-9));

        await RecordCalibrationAsync(control, Today.AddDays(-4), "Failed");
        Assert.Equal(
            "CalibrationEnded", TextOf(await MeasureAsync(measurement, 240, At(Today.AddDays(-3))), "reviewReason"));

        await RecordCalibrationAsync(control, Today.AddDays(-2), "Passed");
        Assert.Equal(
            "CalibrationEnded", TextOf(await MeasureAsync(measurement, 241, At(Today.AddDays(-5))), "reviewReason"));
        Assert.True(IsEmpty(await MeasureAsync(measurement, 242), "reviewReason"));
    }

    [Fact]
    public async Task OtherControlsOfTheDeviceSayNothingAboutItsCalibration()
    {
        var (measurement, device) = await AddWithDeviceAsync();
        await CalibrateByAsync(device, Today.AddDays(-2), "SafetyTest");

        Assert.True(IsEmpty(await MeasureAsync(measurement, 240), "reviewReason"));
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
        await CalibrateByAsync(device, Today.AddDays(-1));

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

    /// <summary>Plans the yearly calibration of a device.</summary>
    private async Task<Guid> CalibrateByAsync(Guid device, DateOnly due, string type = "Calibration")
    {
        var created = await Planner.PostAsync("controls", new
        {
            assetId = device,
            terms = new
            {
                title = "Compare the device",
                type,
                outsideBody = "Laboratory",
                unit = "Month",
                every = 12,
                nextDueOn = Text(due),
                reminderDays = 7,
            },
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"control: {created.Status} {created.Body}");
        return created.Id;
    }

    private async Task RecordCalibrationAsync(Guid control, DateOnly day, string outcome)
    {
        var version = (await Planner.ReadAsync($"controls/{control}")).GetProperty("version").GetInt32();
        var recorded = await Planner.PostAsync(
            $"controls/{control}/records", new { version, performedOn = Text(day), outcome });
        Assert.True(recorded.Status == HttpStatusCode.OK, $"{outcome}: {recorded.Status} {recorded.Body}");
    }
}
