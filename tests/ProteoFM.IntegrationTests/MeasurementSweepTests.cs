using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due meters of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class MeasurementSweepTests(DatabaseFixture database) : MeasurementTestBase(database)
{
    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Trial:Enabled"] = "true",
        ["Trial:Days"] = "30",
        ["Trial:AtEnd"] = "ReadOnly",
    };

    [Fact]
    public async Task TheTaskAndTheCorrectiveWorkShowEachOther()
    {
        var measurement = await AddLimitedAsync(VoltageTerms(nextAt: Now));
        await AskForReadingsAsync();
        await AskForReadingsAsync();
        var task = Assert.Single(await ReadingWorkAsync(measurement));
        Assert.Equal(
            task, (await ReadMeasurementAsync(measurement)).GetProperty("readingWork").GetProperty("id").GetGuid());

        await MeasureAsync(measurement, 251, work: task);

        var corrective = WorkOf(Assert.Single(await AlarmsAsync(measurement)));
        var below = (await Planner.ReadAsync($"work-orders/{task}/dependents")).GetProperty("dependents");
        Assert.Equal(
            corrective,
            Assert.Single(below.EnumerateArray()).GetProperty("details").GetProperty("workOrderId").GetGuid());
        var above = (await Planner.ReadAsync($"work-orders/{corrective}/dependents")).GetProperty("main");
        Assert.Equal(task, above.GetProperty("details").GetProperty("workOrderId").GetGuid());
        foreach (var work in new[] { task, corrective })
        {
            var found = Assert.Single(ItemsOf(await Planner.ReadAsync($"measurements?workOrderId={work}")));
            Assert.Equal(measurement, found.GetProperty("id").GetGuid());
        }

        // The corrective work does not hold up the task, and a reading ends neither.
        await FinishAsync(task);
        Assert.Equal("Open", TextOf(await Planner.ReadAsync($"work-orders/{corrective}"), "status"));
    }

    [Fact]
    public async Task AReadingThatNamesNoTaskAnswersTheOpenOneAndIsLinkedToIt()
    {
        var measurement = await AddLimitedAsync(VoltageTerms(nextAt: Now));
        await AskForReadingsAsync();
        var task = Assert.Single(await ReadingWorkAsync(measurement));

        await MeasureAsync(measurement, 251);

        var corrective = WorkOf(Assert.Single(await AlarmsAsync(measurement)));
        var above = (await Planner.ReadAsync($"work-orders/{corrective}/dependents")).GetProperty("main");
        Assert.Equal(task, above.GetProperty("details").GetProperty("workOrderId").GetGuid());
        Assert.False(MeasurementOf(await ReadMeasurementAsync(measurement)).GetProperty("isOverdue").GetBoolean());
    }

    [Fact]
    public async Task AReadingThatWaitsAnswersNoTask()
    {
        var device = await AddAssetAsync("VM-1");
        var measurement = await AddLimitedAsync(VoltageTerms(Now, device));
        await AskForReadingsAsync();
        await Organization.ExecuteAsync("UPDATE org.assets SET operating_status = 'Faulty' WHERE id = $1", device);

        var waiting = ReadingOf(await MeasureAsync(measurement, 251));

        Assert.True(MeasurementOf(await ReadMeasurementAsync(measurement)).GetProperty("isOverdue").GetBoolean());
        var accepted = await Planner.PostAsync(
            $"measurements/{measurement}/readings/{waiting}/review", new { isAccepted = true, reason = "Checked again." });
        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.False(MeasurementOf(accepted.Body).GetProperty("isOverdue").GetBoolean());
    }

    /// <summary>The task is finished and another one without a category asks, before the planner decides.</summary>
    [Fact]
    public async Task AnAcceptedReadingKeepsTheSensitiveCategoryOfTheTaskThatItAnswered()
    {
        var device = await AddAssetAsync("VM-1");
        var measurement = await AddLimitedAsync(VoltageTerms(Now, device));
        await AskForReadingsAsync();
        var task = Assert.Single(await ReadingWorkAsync(measurement));
        await SpoilAsync(device);
        var waiting = ReadingOf(await MeasureAsync(measurement, 251));

        await ReplaceBySensitiveAsync(measurement, task);
        await AcceptAsync(measurement, waiting);

        Assert.Equal(Category, await FindCategoryOfAlarmWorkAsync(measurement));
    }

    /// <summary>The reading names the work of an older alarm, which everybody may see.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSensitiveTaskIsTheOriginWhenTheReadingNamesOtherWork(bool waits)
    {
        var device = await AddAssetAsync("VM-1");
        var measurement = await AddLimitedAsync(VoltageTerms(device: device));
        await MeasureAsync(measurement, 251);
        var older = WorkOf(Assert.Single(await AlarmsAsync(measurement)));
        await MeasureAsync(measurement, 230);
        await GoToAsync(Now.AddDays(Interval + 1));
        await AskForReadingsAsync();
        var task = Assert.Single(await ReadingWorkAsync(measurement));

        if (waits)
        {
            await SpoilAsync(device);
            var waiting = ReadingOf(await MeasureAsync(measurement, 251, work: older));
            await ReplaceBySensitiveAsync(measurement, task);
            await AcceptAsync(measurement, waiting);
        }
        else
        {
            await MakeSensitiveAsync(task);
            await MeasureAsync(measurement, 251, work: older);
        }

        Assert.Equal(2, (await AlarmsAsync(measurement)).Count);
        Assert.Equal(Category, await FindCategoryOfAlarmWorkAsync(measurement));
    }

    [Fact]
    public async Task ACancelledTaskIsNotTheOriginOfCorrectiveWork()
    {
        var measurement = await AddLimitedAsync(VoltageTerms(nextAt: Now));
        await AskForReadingsAsync();
        var task = Assert.Single(await ReadingWorkAsync(measurement));
        await ActAsync(Planner, task, "cancel", version => new { version, reason = "Nobody was there." });

        await MeasureAsync(measurement, 251);

        var corrective = WorkOf(Assert.Single(await AlarmsAsync(measurement)));
        Assert.True(IsEmpty(await Planner.ReadAsync($"work-orders/{corrective}/dependents"), "main"));
        Assert.True(IsEmpty(Assert.Single(await ReadingsAsync(measurement)), "work"));
    }

    [Fact]
    public async Task ASampleGetsNoMeasurement()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
        var sample = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.assets WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id LIMIT 1",
            Organization.Id))!;

        var refused = await Planner.PostAsync(
            "measurements", new { assetId = sample, kind = Voltage, unit = Volt, terms = VoltageTerms() });

        Assert.Equal((HttpStatusCode.Conflict, "sample.not_allowed"), refused.Refusal);
    }

    private async Task SpoilAsync(Guid device) =>
        await Organization.ExecuteAsync("UPDATE org.assets SET operating_status = 'Faulty' WHERE id = $1", device);

    private async Task MakeSensitiveAsync(Guid work)
    {
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, Category);
        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", Category);
    }

    /// <summary>The task ends as work of a sensitive category, and the worker asks again.</summary>
    private async Task ReplaceBySensitiveAsync(Guid measurement, Guid task)
    {
        await FinishAsync(task);
        await MakeSensitiveAsync(task);
        await GoToAsync(Now.AddHours(2));
        await AskForReadingsAsync();
        Assert.Equal(2, (await ReadingWorkAsync(measurement)).Count);
    }

    private async Task AcceptAsync(Guid measurement, Guid reading)
    {
        var accepted = await Planner.PostAsync(
            $"measurements/{measurement}/readings/{reading}/review", new { isAccepted = true, reason = "Checked again." });
        Assert.True(accepted.Status == HttpStatusCode.OK, $"{accepted.Status} {accepted.Body}");
    }

    /// <summary>Asks the database, because not everybody may see the work.</summary>
    private async Task<Guid?> FindCategoryOfAlarmWorkAsync(Guid measurement) => (await Organization.ExecuteAsync(
        "SELECT work.category_id FROM org.measurement_alarms alarm JOIN org.work_orders work ON work.id = alarm.work_order_id "
        + "WHERE alarm.meter_id = $1 ORDER BY alarm.started_at DESC LIMIT 1", measurement)) as Guid?;
}
