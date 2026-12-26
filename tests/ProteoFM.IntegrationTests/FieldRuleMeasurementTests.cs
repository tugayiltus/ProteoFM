using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A final measurement needs its unit, and one outside its limits opens one follow-up.</summary>
public sealed class FieldRuleMeasurementTests(DatabaseFixture database) : FieldRuleTestBase(database)
{
    private const string FollowUps = "SELECT count(*) FROM org.threshold_follow_ups WHERE work_order_id = $1";

    [Theory]
    [InlineData("Pressure", "Bar", "Megapascal")]
    [InlineData("Temperature", "Celsius", "Fahrenheit")]
    [InlineData("Acidity", "Ph", "Celsius")]
    public async Task EveryQuantityWaitsForItsConfirmedUnit(string quantity, string unit, string other)
    {
        var work = await MeasuredWorkAsync(new { id = First, stage = "HandIn", kind = "FinalMeasurement", quantity, unit });

        Assert.Equal(Unmet("unit_not_confirmed"), (await MeasureAsync(work, 5, other)).Refusal);
        Assert.Equal(Unmet("measurement_required"), (await HandInAsync(work)).Refusal);

        Assert.Equal(HttpStatusCode.OK, (await MeasureAsync(work, 5, unit)).Status);
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Fact]
    public async Task AnExceededLimitOpensOneFollowUpAndNotASecond()
    {
        var work = await MeasuredWorkAsync(Limited(First));
        foreach (var value in new[] { 1m, 6m })
        {
            Assert.Equal(HttpStatusCode.OK, (await MeasureAsync(work, value)).Status);
        }

        Assert.Equal(0L, await Organization.ExecuteAsync(FollowUps, work));

        foreach (var value in new[] { 6.1m, 0.9m, 6.1m })
        {
            Assert.Equal(HttpStatusCode.OK, (await MeasureAsync(work, value)).Status);
        }

        Assert.Equal(1L, await Organization.ExecuteAsync(FollowUps, work));
        Assert.Equal(6.1m, await Organization.ExecuteAsync(
            "SELECT p.value FROM org.threshold_follow_ups f JOIN org.field_proofs p ON p.id = f.proof_id "
            + "WHERE f.work_order_id = $1", work));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 "
            + "AND action = 'work_order.threshold_exceeded'", work));
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);
    }

    [Fact]
    public async Task MeasurementsAtTheSameTimeOpenOneFollowUp()
    {
        var work = await MeasuredWorkAsync(Limited(First));

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => MeasureAsync(work, 9)));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal(1L, await Organization.ExecuteAsync(FollowUps, work));
    }

    [Fact]
    public async Task EveryConditionHasItsOwnFollowUp()
    {
        var work = await MeasuredWorkAsync(Limited(First, "Inlet"), Limited(Second, "Outlet"));

        await MeasureAsync(work, 9);
        await MeasureAsync(work, 9, condition: Second);

        Assert.Equal(2L, await Organization.ExecuteAsync(FollowUps, work));
    }

    private static object Limited(Guid id, string subject = "Pump") => new
    {
        id,
        stage = "HandIn",
        kind = "FinalMeasurement",
        subject,
        quantity = "Pressure",
        unit = "Bar",
        least = 1,
        most = 6,
    };

    private async Task<Guid> MeasuredWorkAsync(params object[] conditions)
    {
        await RuleAsync(conditions);
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        return work;
    }

    private Task<Answer> MeasureAsync(Guid work, decimal value, string unit = "Bar", Guid? condition = null) =>
        ProveAsync(Technician.Client, work, condition ?? First, new { value, unit });
}
