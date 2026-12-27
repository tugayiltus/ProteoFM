using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Counts what was planned, done and cleaned again, by zone and shift.</summary>
public sealed class CleaningReportTests(DatabaseFixture database, StorageFixture storage)
    : CleaningTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Report = "reports/cleaning";

    private static (string? Zone, string? Shift, int Rounds, int Complete, int Planned, int Done, int MadeUp, int Again) CountsOf(
        JsonElement row) => (
            TextOf(row, "zoneName"), TextOf(row, "shift"), row.GetProperty("rounds").GetInt32(),
            row.GetProperty("completeRounds").GetInt32(), row.GetProperty("planned").GetInt32(),
            row.GetProperty("done").GetInt32(), row.GetProperty("madeUp").GetInt32(),
            row.GetProperty("cleanedAgain").GetInt32());

    private static List<JsonElement> RowsOf(JsonElement report) => [.. report.EnumerateArray()];

    [Fact]
    public async Task EachZoneAndShiftCountsPlannedDoneAndCleanedAgain()
    {
        // Early: one round of three with a place left out, which is made up for, and a place that is cleaned again.
        var early = await StartedCleaningAsync();
        await LeaveOutAsync(Walker, early, 0);
        await CleanAsync(early, 1);
        await CleanAsync(early, 2);
        var sentBack = await CheckAsync(Planner, early, "CleanAgain", "Stains.", IdOf(StopOf(early, 1)));
        Assert.True(sentBack.Status == HttpStatusCode.OK, $"check: {sentBack.Status} {sentBack.Body}");
        await CleanAsync(await CleaningAsync(sentBack.Body.GetProperty("makeUpRoundId").GetGuid()), 0);
        await CleanAsync(await CleaningAsync(sentBack.Body.GetProperty("againRoundId").GetGuid()), 0);

        // Late: one complete round of one place, and one that nobody has begun.
        var late = (await AddCleaningAsync("Late", Places[0])).Id;
        await CleanAsync(await StartCleaningAsync(late), 0);
        await StartCleaningAsync(late);

        var rows = RowsOf(await Planner.ReadAsync(Report));

        Assert.Equal([("ZONE", "Early", 1, 0, 3, 2, 1, 1), ("ZONE", "Late", 2, 1, 2, 1, 0, 0)], rows.Select(CountsOf));
        Assert.All(rows, row => Assert.Equal(Organization.FacilityId, row.GetProperty("facilityId").GetGuid()));
    }

    [Fact]
    public async Task ARoundCountsOnTheDayOnWhichItBegins()
    {
        await StartedCleaningAsync(Places[0]);

        Assert.Single(RowsOf(await Planner.ReadAsync($"{Report}?from={Today.AddDays(-1):O}&to={Today.AddDays(1):O}")));
        Assert.Empty(RowsOf(await Planner.ReadAsync($"{Report}?from={Today.AddDays(2):O}&to={Today.AddDays(3):O}")));
        Assert.Empty(RowsOf(await Planner.ReadAsync($"{Report}?facilityId={Guid.NewGuid()}")));
    }

    [Fact]
    public async Task OnlyWhoeverSeesReportsReadsIt()
    {
        var planner = await SignInAsync("plan", Role.Planner);
        var other = await Admin.AddFacilityAsync("OTHER");
        await StartedCleaningAsync(Places[0]);

        Assert.Equal(Forbidden, (await Walker.GetAsync(Report)).Refusal);
        Assert.Single(RowsOf(await planner.Client.ReadAsync(Report)));
        Assert.Empty(RowsOf(await planner.Client.ReadAsync($"{Report}?facilityId={other}")));
    }
}
