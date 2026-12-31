using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>V05, V07 and A21: what assets did, and what they used.</summary>
public sealed class OperationAssetViewTests(DatabaseFixture database) : OperationTestBase(database)
{
    private DateOnly Yesterday => Today.AddDays(-1);

    [Fact]
    public async Task RunningPlannedUnplannedAndUnknownTimeStayApart()
    {
        // Nobody recorded anything before the first stop, so nothing is known until then.
        await StopAsync(isPlanned: true, 6 * 60, 7 * 60);
        await StopAsync(isPlanned: false, 9 * 60, 11 * 60);

        var view = await Admin.OperationAsync("V05", On(Yesterday));

        var rows = view.Rows.Where(row => row.Key!.StartsWith(Machine.ToString(), StringComparison.Ordinal)).ToList();
        Assert.Equal(
            ["AssetUnknown", "AssetPlannedStop", "AssetRunning", "AssetUnplannedStop", "AssetRunning"],
            rows.Select(row => row.Term("Condition")));
        Assert.Equal(
            (900m, 60m, 120m, 360m),
            (SumOf("RunningMinutes"), SumOf("PlannedStopMinutes"), SumOf("UnplannedStopMinutes"), SumOf("UnknownMinutes")));
        Assert.Equal(At(Yesterday, 0), rows[0].At("FromAt"));
        Assert.All(rows.Zip(rows.Skip(1)), pair => Assert.Equal(pair.First.At("UntilAt"), pair.Second.At("FromAt")));
        Assert.Equal(At(Today, 0), rows[^1].At("UntilAt"));

        // The other asset has no record at all. That is a whole day unknown and none running.
        Assert.Equal(360m + (24 * 60), view.Totals.Value("UnknownMinutes"));
        Assert.Equal(900m, view.Totals.Value("RunningMinutes"));

        decimal? SumOf(string column) => rows.Sum(row => row.Value(column));
    }

    [Fact]
    public async Task TheConditionNeedsTheRightToSeeAssetsAndTakesNoFilterOfWorks()
    {
        var person = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(person, "Reader", "ViewReports", "ViewWorkOrders");

        Assert.Equal(Forbidden, (await person.Client.TryOperationAsync("V05")).Refusal);
        Assert.Equal(["priority"], (await Admin.TryOperationAsync("V05", "&priority=High")).Fields);
    }

    private static string On(DateOnly day) => $"&from={Text(day)}&to={Text(day)}";

    private async Task StopAsync(bool isPlanned, int from, int until) => await SucceedAsync(
        Admin.PostAsync($"assets/{Machine}/downtimes", new
        {
            isPlanned,
            startedAt = At(Yesterday, from),
            endedAt = At(Yesterday, until),
            reason = "The belt was changed.",
        }),
        HttpStatusCode.Created);
}
