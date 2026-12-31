using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>V08: what inspections found and how long it took to put it right.</summary>
public sealed class OperationInspectionViewTests(DatabaseFixture database) : FindingTestBase(database)
{
    private const decimal TwoDays = 2 * 24 * 60;

    [Fact]
    public async Task AnswersResultsAndCorrectionsStandTogetherForEachInspection()
    {
        var (failed, finding) = await CorrectedFindingAsync();
        await PassAsync(TimeSpan.FromDays(2));
        await VerifyAsync(Planner.Client, finding);
        var passed = await OfWorkAsync(await TwoQuestionsAsync());
        await HandInAsync(passed, isDry: true);
        await OwnAsync(await TwoQuestionsAsync());

        var view = await Admin.OperationAsync("V08");

        // The newest is the first, and an inspection that nobody handed in has no result yet.
        Assert.Equal([passed.ToString(), failed.ToString()], view.Rows.Select(row => row.Key));
        var (good, bad) = (view.Rows[0], view.Rows[1]);
        Assert.Equal(
            ("InspectionConforming", 2m, 100m, 0m, 0m, 1m),
            (good.Term("Conformity"), good.Value("Answered"), good.Value("AnsweredRate"), good.Value("CriticalFailures"),
                good.Value("FindingCount"), good.Value("Works")));
        Assert.Equal("NoSamples", good.Gap("CorrectionMinutes"));

        // The finding is closed by now. What the inspection found that day stays as it was.
        Assert.Equal(
            ("InspectionNonconforming", 1m, 1m, 1m, TwoDays, 0m),
            (bad.Term("Conformity"), bad.Value("CriticalFailures"), bad.Value("FindingCount"), bad.Value("Corrected"),
                bad.Value("CorrectionMinutes"), bad.Value("Works")));
        Assert.Equal(
            (4m, 1m, TwoDays, 1m),
            (view.Totals.Value("Answered"), view.Totals.Value("CriticalFailures"), view.Totals.Value("CorrectionMinutes"),
                view.Totals.Value("Works")));
        Assert.Single(ItemsOf((await Admin.TryWorksAsync("V08", "Works", passed.ToString())).Body));
    }

    [Fact]
    public async Task ACorrectionThatWasRefusedIsNoCorrection()
    {
        var (_, finding) = await CorrectedFindingAsync();
        await VerifyAsync(Planner.Client, finding, passed: false);

        var row = Assert.Single((await Admin.OperationAsync("V08")).Rows);

        Assert.Equal((1m, 0m, "NoSamples"), (row.Value("FindingCount"), row.Value("Corrected"), row.Gap("CorrectionMinutes")));
    }

    [Fact]
    public async Task WhoeverMayNotOpenAnInspectionDoesNotFindItHere()
    {
        await CriticalFindingAsync();
        await HandInAsync(await OfWorkAsync(await TwoQuestionsAsync()));
        var reader = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(reader, "Reader", "ViewReports", "ViewWorkOrders");

        Assert.Empty((await reader.Client.OperationAsync("V08")).Rows);
        Assert.Equal(2, (await Planner.Client.OperationAsync("V08")).Rows.Count);
        Assert.Equal(["priority"], (await Admin.TryOperationAsync("V08", "&priority=High")).Fields);
    }

    [Fact]
    public async Task ADayWithoutInspectionsHasNoRate()
    {
        var view = await Admin.OperationAsync("V08");

        Assert.Empty(view.Rows);
        Assert.Equal((0m, "NoSamples"), (view.Totals.Value("Answered"), view.Totals.Gap("AnsweredRate")));
    }
}
