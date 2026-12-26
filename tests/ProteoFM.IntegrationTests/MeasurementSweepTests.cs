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
}
