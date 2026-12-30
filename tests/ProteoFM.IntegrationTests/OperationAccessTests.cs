using System.Net;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What each reader gets from the operation views, and that a count and its list are the same works.</summary>
public sealed class OperationAccessTests(DatabaseFixture database) : OperationTestBase(database)
{
    private static readonly string[] TimeColumns = ["NetMinutes", "ElapsedMinutes", "WaitingMinutes"];

    [Fact]
    public async Task EveryCountOpensAsManyWorksForTheSameReader()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var team = await CreateTeamAsync(Member);
        await SpendAsync(await AddClosedAsync(more: new { assetId = Machine }), Member, 30);
        await AddClosedAsync(more: new { assignment = new { teamId = team } });
        var late = await AddWorkAsync(new { assignment = new { assigneeId = Member } });
        await PlaceAsync(late, Now.AddDays(-9));
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET department_id = $2, due_at = $3 WHERE id = $1", late, Department, Now.AddDays(-1));
        await HireAsync("Lift");
        var far = await Admin.AddFacilityAsync("FAR");
        await AddWorkAsync(new { facilityId = far });
        await ActAsync(Admin, await AddWorkAsync(), "postpone", version => new { version, until = Now.AddDays(1) });

        // Few days, because every day of the trend is a row with four counts.
        var days = $"&from={Text(Today.AddDays(-9))}&to={Text(Today)}";
        var seen = 0m;
        foreach (var reader in new[] { Admin, planner.Client })
        {
            foreach (var id in OperationViews.Ids)
            {
                var view = await reader.OperationAsync(id, days);
                foreach (var row in view.Rows.Append(view.Totals))
                {
                    foreach (var figure in view.Counts)
                    {
                        var works = (await SucceedAsync(reader.TryWorksAsync(id, figure, row.Key, days))).Body;
                        Assert.True(
                            row.Value(figure) == works.GetProperty("total").GetInt32()
                                && ItemsOf(works).Count == row.Value(figure),
                            $"{id} {row.Key} {figure}: {row.Value(figure)} {works}");
                        seen += row.Value(figure)!.Value;
                    }
                }
            }
        }

        Assert.True(seen > 0);
        // The site that the planner does not have is in no count.
        Assert.Equal(1m, (await Admin.OperationAsync("OP09")).Totals.Value("Works")
            - (await planner.Client.OperationAsync("OP09")).Totals.Value("Works"));
        Assert.Equal(Forbidden, (await planner.Client.TryOperationAsync("OP09", $"&facilityId={far}")).Refusal);
    }

    [Fact]
    public async Task WithoutTheRightToSeePersonsNobodyIsNamedAndNobodyCanBeGuessed()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var work = await AddClosedAsync(more: new { assignment = new { assigneeId = Member } });
        await SpendAsync(work, Member, 20);

        var (rate, times, task) = (await planner.OperationAsync("OP01"), await planner.OperationAsync("OP03"),
            Assert.Single((await planner.OperationAsync("OP11")).Rows));

        Assert.True(rate.HidesPersons);
        Assert.All([rate.Totals, .. rate.Rows], row => Assert.Equal(
            ("FewPersons", "FewPersons", 1m), (row.Gap("NetMinutes"), row.Gap("WorksPerHour"), row.Value("Completed"))));
        Assert.All(TimeColumns, column => Assert.Equal("FewPersons", Assert.Single(times.Rows).Gap(column)));
        Assert.Equal(("NoRight", "NoRight"), (task.Gap("OpenedBy"), task.Gap("NetMinutes")));
        Assert.Equal(Forbidden, (await planner.TryOperationAsync("OP03", "&byPerson=true")).Refusal);

        var listed = Assert.Single(ItemsOf((await planner.TryWorksAsync("OP01", "Completed")).Body));
        Assert.True(listed.GetProperty("hidesPerson").GetBoolean());
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null),
            (listed.GetProperty("assigneeName").ValueKind, listed.GetProperty("workMinutes").ValueKind));

        var file = Encoding.UTF8.GetString(
            await planner.ReadBytesAsync("reports/operations/OP11/export?format=Csv&language=en"));
        Assert.Contains("No permission", file, StringComparison.Ordinal);
        Assert.DoesNotContain(EmailOf("tech"), file, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTimeOfThreePeopleIsShownToSomebodyWhoSeesNoPersons()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var work = await AddClosedAsync();
        await SpendAsync(work, Member, 20);
        await SpendAsync(work, (await SignInAsync("second", Role.Technician)).Member, 20);
        Assert.Equal("FewPersons", (await planner.OperationAsync("OP01")).Totals.Gap("NetMinutes"));

        await SpendAsync(work, (await SignInAsync("third", Role.Technician)).Member, 20);

        Assert.Equal(60m, (await planner.OperationAsync("OP01")).Totals.Value("NetMinutes"));
    }

    [Fact]
    public async Task CostsVendorsPlacesAndPlansEachNeedTheirOwnRight()
    {
        var work = await AddClosedAsync();
        await AddCostAsync(100, new { workOrderId = work });
        await HireAsync("Lift");
        var person = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(person, "Reader", "ViewReports", "ViewWorkOrders");
        var reader = person.Client;

        var task = (await reader.OperationAsync("OP11")).Rows.Single(row => row.Key == work.ToString());

        Assert.Equal("NoRight", task.Gap("Cost"));
        Assert.Empty((await reader.OperationAsync("OP02")).Rows);
        Assert.All((await reader.OperationAsync("OP08")).Rows, row => Assert.Equal("NoRight", row.Gap("Building")));
        Assert.Equal(Forbidden, (await reader.TryOperationAsync("OP05")).Refusal);
        Assert.Equal(["OP05", "OP06"], (await reader.ReadAsync("reports/operations")).EnumerateArray()
            .Where(view => TextOf(view, "obstacle") == "NoRight").Select(view => TextOf(view, "id")));
    }

    [Fact]
    public async Task WithoutTheRightToSeeReportsThereIsNoView()
    {
        Assert.Equal(Forbidden, (await Technician.GetAsync("reports/operations")).Refusal);
        Assert.Equal(Forbidden, (await Technician.TryOperationAsync("OP01")).Refusal);
        Assert.Equal(Forbidden, (await Technician.TryWorksAsync("OP01", "Completed")).Refusal);
        Assert.Equal(
            Forbidden, (await Technician.GetAsync("reports/operations/OP01/export?format=Csv&language=en")).Refusal);
    }

    [Fact]
    public async Task HiddenWorkIsInNoCountAndNoFile()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        await AddWorkAsync(new { categoryId = Category, title = "Secret pump" });
        await SucceedAsync(MakeSensitiveAsync(Category, await CreateTeamAsync(Member)));

        foreach (var id in new[] { "OP07", "OP08", "OP09", "OP10", "OP11" })
        {
            Assert.Equal(0m, (await planner.Client.OperationAsync(id)).Totals.Value("Works"));
        }

        Assert.DoesNotContain("Secret", Encoding.UTF8.GetString(
            await planner.Client.ReadBytesAsync("reports/operations/OP11/export?format=Csv&language=en")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkOfAnotherKindThanTheReaderMaySeeIsNotCounted()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        await AddWorkAsync();
        await LimitToAsync(planner.Member, "preventive");

        Assert.Equal(0m, (await planner.Client.OperationAsync("OP09")).Totals.Value("Works"));
        Assert.Equal(["workTypeId"], (await planner.Client.TryOperationAsync("OP09", $"&workTypeId={WorkType}")).Fields);
    }

    [Theory]
    [InlineData("OP01", "&fromTime=10:00", "fromTime")]
    [InlineData("OP01", "&from=2026-03-02&to=2026-03-02&fromTime=12:00&toTime=12:00", "toTime")]
    [InlineData("OP01", "&status=99", "status")]
    [InlineData("OP01", "&status=PendingApproval", "status")]
    [InlineData("OP05", "&status=Closed", "status")]
    [InlineData("OP01", "&byPerson=true", "byPerson")]
    [InlineData("OP01", "&teamId=00000000-0000-0000-0000-000000000001", "teamId")]
    [InlineData("OP01", "&departmentId=00000000-0000-0000-0000-000000000001", "departmentId")]
    [InlineData("OP01", "&workTypeId=00000000-0000-0000-0000-000000000001", "workTypeId")]
    public async Task AWrongFilterIsRefusedAndNamed(string view, string query, string field) =>
        Assert.Equal([field], (await Admin.TryOperationAsync(view, query)).Fields);

    [Fact]
    public async Task ATeamOfASiteThatTheReaderDoesNotHaveIsAsUnknownAsAnyOther()
    {
        var planner = await SignInAsync("planner", Role.Planner);
        var far = await Admin.AddFacilityAsync("FAR");
        var team = (await SucceedAsync(
            Admin.PostAsync("teams", new { facilityId = far, name = "Far" }), HttpStatusCode.Created)).Id;

        Assert.Equal(["teamId"], (await planner.Client.TryOperationAsync("OP01", $"&teamId={team}")).Fields);
        Assert.Equal(0m, (await Admin.OperationAsync("OP01", $"&teamId={team}")).Totals.Value("Completed"));
    }

    [Fact]
    public async Task AnUnknownViewRowOrFigureIsNotAnswered()
    {
        Assert.Equal(NotFound, (await Admin.TryOperationAsync("OP12")).Refusal);
        Assert.Equal(NotFound, (await Admin.TryWorksAsync("OP01", "Completed", "nothing")).Refusal);
        Assert.Equal(["figure"], (await Admin.TryWorksAsync("OP01", "NetMinutes")).Fields);
        Assert.Equal(["figure"], (await Admin.TryWorksAsync("OP01", "99")).Fields);
        Assert.Equal(Refused("report.range"), (await Admin.TryOperationAsync("OP01", "&from=2025-01-01&to=2026-03-01")).Refusal);
    }
}
