using System.Text;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The filters that all operation views share. Each one narrows the answer or is refused, and none is passed over.</summary>
public sealed class OperationFilterTests(DatabaseFixture database) : OperationTestBase(database)
{
    private const string Unknown = "00000000-0000-0000-0000-000000000001";

    /// <summary>Half past ten in the evening of the first site. It is another hour in Berlin, in summer and in winter.</summary>
    private const int LateEvening = (22 * 60) + 30;

    [Fact]
    public async Task TheHourIsReadFromTheClockOfEachSite()
    {
        var berlin = await AddSiteAsync("Europe/Berlin");
        var moment = At(Today.AddDays(-2), LateEvening);
        var (here, there) = (await AddWorkAsync(), await AddWorkAsync(new { facilityId = berlin }));
        await PlaceAsync(here, moment);
        await PlaceAsync(there, moment);
        var hourThere = TimeZoneInfo.ConvertTime(moment, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).Hour;

        Assert.Equal([here.ToString()], await KeysAsync("&hour=22"));
        Assert.Equal([there.ToString()], await KeysAsync($"&hour={hourThere}"));
        Assert.Empty(await KeysAsync("&hour=12"));
    }

    [Fact]
    public async Task AShiftTakesTheWorkThatWasEnteredWhileItWasOn()
    {
        var shift = await AddRunningShiftAsync();
        var (during, before) = (await AddWorkAsync(), await AddWorkAsync());
        await PlaceAsync(before, Now.AddHours(-3));
        var yesterday = await AddWorkAsync();
        await PlaceAsync(yesterday, Now.AddDays(-1));

        Assert.Equal(
            new[] { during.ToString(), yesterday.ToString() }.Order(), (await KeysAsync($"&shiftId={shift}")).Order());

        var reader = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(reader, "Reader", "ViewReports", "ViewWorkOrders");
        Assert.Equal(["shiftId"], (await reader.Client.TryOperationAsync("OP11", $"&shiftId={shift}")).Fields);
    }

    [Fact]
    public async Task PriorityAndPersonNarrowEveryFigureTheListAndTheFile()
    {
        var mine = await AddWorkAsync(new { priority = "High", title = "Mine", assignment = new { assigneeId = Member } });
        await AddWorkAsync(new { title = "Of nobody" });
        var query = $"&priority=High&assigneeId={Member}";

        Assert.Equal([mine.ToString()], await KeysAsync(query));
        Assert.Equal(1m, (await Admin.OperationAsync("OP09", query)).Totals.Value("Works"));
        Assert.Equal(mine, Assert.Single(ItemsOf((await Admin.TryWorksAsync("OP09", "Works", null, query)).Body))
            .GetProperty("id").GetGuid());
        var file = Encoding.UTF8.GetString(
            await Admin.ReadBytesAsync($"reports/operations/OP11/export?format=Csv&language=en{query}"));
        Assert.Contains("Mine", file, StringComparison.Ordinal);
        Assert.DoesNotContain("Of nobody", file, StringComparison.Ordinal);
        Assert.Empty(await KeysAsync($"&priority=Low&assigneeId={Member}"));
    }

    [Fact]
    public async Task WhoeverSeesNoPersonsCannotAskForOne()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;

        Assert.Equal(Forbidden, (await planner.TryOperationAsync("OP11", $"&assigneeId={Member}")).Refusal);
        Assert.Equal(Forbidden, (await planner.TryWorksAsync("OP09", "Works", null, $"&assigneeId={Member}")).Refusal);
    }

    [Theory]
    [InlineData("OP01", "&priority=99", "priority")]
    [InlineData("OP01", "&hour=24", "hour")]
    [InlineData("OP01", "&hour=-1", "hour")]
    [InlineData("OP01", "&assigneeId=" + Unknown, "assigneeId")]
    [InlineData("OP01", "&shiftId=" + Unknown, "shiftId")]
    [InlineData("OP05", "&priority=High", "priority")]
    [InlineData("OP05", "&hour=8", "hour")]
    [InlineData("OP06", "&shiftId=" + Unknown, "shiftId")]
    [InlineData("OP06", "&assigneeId=" + Unknown, "assigneeId")]
    public async Task AWrongOrUnfittingFilterIsRefusedInTheViewAndTheFile(string view, string query, string field)
    {
        Assert.Equal([field], (await Admin.TryOperationAsync(view, query)).Fields);
        Assert.Equal(
            [field], (await Admin.GetAsync($"reports/operations/{view}/export?format=Csv&language=en{query}")).Fields);
    }

    [Theory]
    [InlineData("&hour=24", "hour")]
    [InlineData("&shiftId=" + Unknown, "shiftId")]
    [InlineData("&priority=99", "priority")]
    public async Task AWrongFilterIsRefusedForTheWorksBehindACountToo(string query, string field) =>
        Assert.Equal([field], (await Admin.TryWorksAsync("OP09", "Works", null, query)).Fields);

    [Fact]
    public async Task EachViewNamesTheFiltersThatItTakes()
    {
        var views = (await Admin.ReadAsync("reports/operations")).EnumerateArray().ToDictionary(
            view => TextOf(view, "id")!,
            view => view.GetProperty("filters").EnumerateArray().Select(name => name.GetString()!).ToList());

        Assert.Equal(["WorkType", "Department", "Team"], views["OP05"]);
        Assert.Contains("Status", views["OP06"]);
        Assert.Equal(["WorkType", "Status", "Priority", "Department", "Team", "Assignee", "Shift", "Hour"], views["OP09"]);
    }

    private async Task<IReadOnlyList<string>> KeysAsync(string query) =>
        [.. (await Admin.OperationAsync("OP11", query)).Rows.Select(row => row.Key!)];
}
