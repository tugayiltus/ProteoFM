using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class MeasurementAlarmTests(DatabaseFixture database) : MeasurementTestBase(database)
{
    [Fact]
    public async Task TheLimitItselfIsGoodAndOnePastItMakesOneAlarmAndOneWork()
    {
        var measurement = await AddLimitedAsync();

        await MeasureAsync(measurement, 250);
        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());

        await MeasureAsync(measurement, 251);

        var alarm = Assert.Single(await AlarmsAsync(measurement));
        Assert.True(IsOpen(alarm));
        Assert.Equal(251, alarm.GetProperty("value").GetDecimal());
        Assert.Equal(1, await CountWorkAsync());
        var work = await Planner.ReadAsync($"work-orders/{WorkOf(alarm)}");
        Assert.Equal(AlarmTitle, TextOf(work, "title"));
        Assert.Equal("High", TextOf(work, "priority"));
        Assert.Equal(Team, work.GetProperty("team").GetProperty("id").GetGuid());
        Assert.Equal(
            alarm.GetProperty("id").GetGuid(),
            (await ReadMeasurementAsync(measurement)).GetProperty("alarm").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task TheSameValueAgainMakesNothingMore()
    {
        var measurement = await AddLimitedAsync();

        await MeasureAsync(measurement, 251);
        await MeasureAsync(measurement, 251);
        await MeasureAsync(measurement, 300);

        Assert.Single(await AlarmsAsync(measurement));
        Assert.Equal(1, await CountWorkAsync());
        Assert.Equal(3, (await ReadingsAsync(measurement)).Count);
    }

    [Fact]
    public async Task TwoBadReadingsAtOnceMakeOneAlarmAndOneWork()
    {
        var measurement = await AddLimitedAsync();
        var now = Now;

        var answers = await Task.WhenAll(SendAsync(measurement, 260, now), SendAsync(measurement, 270, now));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Single(await AlarmsAsync(measurement));
        Assert.Equal(1, await CountWorkAsync());
    }

    [Fact]
    public async Task AGoodValueEndsTheAlarmAndTheWorkStillNeedsItsApproval()
    {
        var measurement = await AddLimitedAsync();
        await MeasureAsync(measurement, 251);
        var work = WorkOf(Assert.Single(await AlarmsAsync(measurement)));

        var good = await MeasureAsync(measurement, 230);

        var alarm = Assert.Single(await AlarmsAsync(measurement));
        Assert.False(IsOpen(alarm));
        Assert.Equal(ReadingOf(good), alarm.GetProperty("endingReadingId").GetGuid());
        Assert.Equal("Open", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "status"));

        await DeliverWorkAsync(work);
        await MeasureAsync(measurement, 230);
        Assert.Equal("PendingReview", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "status"));

        await ActAsync(Planner, work, "close");
        Assert.Equal("Closed", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "status"));
    }

    [Fact]
    public async Task ANewBreakIsAnotherAlarmWithItsOwnWork()
    {
        var measurement = await AddLimitedAsync();
        foreach (var value in new[] { 251m, 250m, 252m })
        {
            await MeasureAsync(measurement, value);
        }

        var alarms = await AlarmsAsync(measurement);

        Assert.Equal(2, alarms.Count);
        Assert.True(IsOpen(alarms[0]));
        Assert.False(IsOpen(alarms[1]));
        Assert.NotEqual(WorkOf(alarms[0]), WorkOf(alarms[1]));
        Assert.Equal(2, await CountWorkAsync());
    }

    [Fact]
    public async Task ALateReadingNeitherOpensNorEndsAnAlarm()
    {
        var measurement = await AddLimitedAsync();
        var start = Now;
        await GoToAsync(start.AddHours(5));

        await MeasureAsync(measurement, 230, start.AddHours(2));
        await MeasureAsync(measurement, 300, start.AddHours(1));
        Assert.Empty(await AlarmsAsync(measurement));

        await MeasureAsync(measurement, 300, start.AddHours(4));
        await MeasureAsync(measurement, 230, start.AddHours(3));

        Assert.True(IsOpen(Assert.Single(await AlarmsAsync(measurement))));
        Assert.Equal(1, await CountWorkAsync());
        Assert.Equal(4, (await ReadingsAsync(measurement)).Count);
        var present = MeasurementOf(await ReadMeasurementAsync(measurement)).GetProperty("present");
        Assert.Equal(300, present.GetProperty("value").GetDecimal());
    }

    [Fact]
    public async Task AnOldSampleOpensNoAlarm()
    {
        var measurement = await AddLimitedAsync();
        var start = Now;
        await GoToAsync(start.AddDays(Interval + 2));

        await MeasureAsync(measurement, 300, start.AddDays(1));

        Assert.Empty(await AlarmsAsync(measurement));
        Assert.Equal(0, await CountWorkAsync());
        Assert.Single(await ReadingsAsync(measurement));
    }

    [Fact]
    public async Task AReadingIsJudgedByTheLimitOfItsTime()
    {
        var measurement = await AddLimitedAsync();
        var start = Now;
        await AddLimitAsync(measurement, Above(300, start.AddHours(2)));
        await GoToAsync(start.AddHours(4));

        await MeasureAsync(measurement, 260, start.AddHours(1));
        Assert.True(IsOpen(Assert.Single(await AlarmsAsync(measurement))));

        await MeasureAsync(measurement, 260, start.AddHours(3));
        Assert.False(IsOpen(Assert.Single(await AlarmsAsync(measurement))));
    }

    [Fact]
    public async Task ANewLimitDoesNotJudgeOlderReadings()
    {
        var measurement = await AddMeasurementAsync();
        await MeasureAsync(measurement, 300);

        await AddLimitAsync(measurement, Above(Highest));
        Assert.Empty(await AlarmsAsync(measurement));

        await MeasureAsync(measurement, 300);
        Assert.Single(await AlarmsAsync(measurement));
    }

    [Fact]
    public async Task ALimitWithoutWorkOpensOnlyTheAlarm()
    {
        var measurement = await AddMeasurementAsync();
        await AddLimitAsync(measurement, new LimitBody(null, "Outside", 210, Highest, MakesWork: false, null, null));

        await MeasureAsync(measurement, 209);

        Assert.True(IsEmpty(Assert.Single(await AlarmsAsync(measurement)), "work"));
        Assert.Equal(0, await CountWorkAsync());
    }

    [Fact]
    public async Task ALocationIsMeasuredLikeAnAsset()
    {
        var room = (await Admin.PostAsync("locations", new
        {
            parentId = Organization.FacilityId,
            kind = "Building",
            code = "ROOM",
            name = "Electrical room",
        })).Id;
        var measurement = await AddMeasurementAsync(location: room);
        await AddLimitAsync(measurement, Above(Highest));

        await MeasureAsync(measurement, 251);

        var item = MeasurementOf(await ReadMeasurementAsync(measurement));
        Assert.Equal(room, item.GetProperty("location").GetProperty("id").GetGuid());
        Assert.True(IsEmpty(item, "asset"));
        Assert.Equal(Organization.FacilityId, item.GetProperty("facilityId").GetGuid());
        var work = WorkOf(Assert.Single(await AlarmsAsync(measurement)));
        Assert.Equal(Team, (await Planner.ReadAsync($"work-orders/{work}")).GetProperty("team").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ThePlannersHearOfAnAlarmWhoseWorkHasNoTeam()
    {
        const string ToldPlanners =
            "SELECT count(*) FROM platform.outbox event WHERE event.tenant_id = $1 AND event.type = 'notification.requested' "
            + "AND position('alarm:' in event.payload::text) > 0 AND EXISTS (SELECT 1 FROM org.measurement_limits version "
            + "WHERE version.tenant_id = $1 AND position(version.created_by::text in event.payload::text) > 0)";
        var measurement = await AddLimitedAsync();
        await MeasureAsync(measurement, 251);
        await MeasureAsync(measurement, 230);
        Assert.Equal(0, await CountAsync(ToldPlanners));

        await MoveAssetAsync(Pump, await Admin.AddFacilityAsync("NORTH"));
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        var recorded = await SendAsync(measurement, 251, person: Planner);

        Assert.True(recorded.Status == HttpStatusCode.OK, $"{recorded.Status} {recorded.Body}");
        var work = WorkOf((await AlarmsAsync(measurement))[0]);
        Assert.True(IsEmpty(await Planner.ReadAsync($"work-orders/{work}"), "team"));
        Assert.Equal(1, await CountAsync(ToldPlanners));
    }

    [Fact]
    public async Task AReadingThatHadToWaitForAnotherOneGetsTheTimeAtWhichItIsHandled()
    {
        var measurement = await AddMeasurementAsync();
        await using var other = await HoldAsync(measurement);
        var sent = SendAsync(measurement, 230);
        await other.CommitWhenBlockedAsync(() => Api.Clock.Advance(TimeSpan.FromMinutes(5)));

        Assert.Equal(HttpStatusCode.OK, (await sent).Status);

        var reading = Assert.Single(await ReadingsAsync(measurement));
        Assert.Equal(Now, reading.GetProperty("recordedAt").GetDateTimeOffset());
        Assert.Equal(Now, reading.GetProperty("observedAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task ALimitThatHadToWaitForAReadingDoesNotStartBeforeIt()
    {
        var measurement = await AddMeasurementAsync();
        await using var other = await HoldAsync(measurement);
        var sent = Planner.PostAsync($"measurements/{measurement}/limits", Above(Highest));
        await other.CommitWhenBlockedAsync(() => Api.Clock.Advance(TimeSpan.FromMinutes(5)));

        Assert.Equal(HttpStatusCode.OK, (await sent).Status);

        var limit = Assert.Single(ItemsOf(await Planner.ReadAsync($"measurements/{measurement}/limits")));
        Assert.True(limit.GetProperty("validFrom").GetDateTimeOffset() >= Now);
    }

    [Fact]
    public async Task WorkOfASensitiveCategoryIsNotShownWithItsAlarm()
    {
        var measurement = await AddLimitedAsync();
        await MeasureAsync(measurement, 251);
        var work = WorkOf(Assert.Single(await AlarmsAsync(measurement, Technician)));

        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, Category);
        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", Category);

        Assert.True(IsEmpty(Assert.Single(await AlarmsAsync(measurement, Technician)), "work"));
        Assert.True(IsEmpty((await Technician.ReadAsync($"measurements/{measurement}")).GetProperty("alarm"), "work"));
        Assert.Empty(ItemsOf(await Technician.ReadAsync($"measurements?workOrderId={work}")));
    }

    [Fact]
    public async Task WorkOutsideTheLimitOfAPersonIsNotShownWithItsMeasurement()
    {
        var measurement = await AddLimitedAsync();
        await MeasureAsync(measurement, 251);
        var work = WorkOf(Assert.Single(await AlarmsAsync(measurement, Technician)));
        await MeasureAsync(measurement, 252, work: work);
        Assert.Single(await NamedAsync());

        await LimitToAsync(Member, "calibration");

        Assert.Empty(await NamedAsync());
        Assert.True(IsEmpty(Assert.Single(await AlarmsAsync(measurement, Technician)), "work"));
        Assert.True(IsEmpty((await Technician.ReadAsync($"measurements/{measurement}")).GetProperty("alarm"), "work"));
        Assert.Empty(ItemsOf(await Technician.ReadAsync($"measurements?workOrderId={work}")));
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "measurement.wrong_work"),
            (await SendAsync(measurement, 253, work: work)).Refusal);
        Assert.Equal(work, WorkOf(Assert.Single(await AlarmsAsync(measurement))));

        async Task<IEnumerable<JsonElement>> NamedAsync() =>
            ItemsOf(await Technician.ReadAsync($"measurements/{measurement}/readings")).Where(row => !IsEmpty(row, "work"));
    }

    private Task<HeldOrganization> HoldAsync(Guid measurement) => HeldOrganization.HoldRecordAsync(
        Database, Organization, "SELECT 1 FROM org.meters WHERE id = $1 FOR UPDATE", measurement);
}
