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
                        if (row.Gap(figure) is not null)
                        {
                            Assert.Equal(NotFound, (await reader.TryWorksAsync(id, figure, row.Key, days)).Refusal);
                            continue;
                        }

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
    public async Task WithoutTheRightToSeePersonsAServiceJobShowsNeitherItsArrivalNorItsStart()
    {
        const string Export = "reports/operations/OP02/export?format=Csv&language=en";
        const string Hidden = "No permission";
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var work = await AddClosedAsync();
        await SpendAsync(work, Member, 20);
        await VisitAsync(work, Now.AddMinutes(-605));

        var (known, seen) = (Assert.Single((await Admin.OperationAsync("OP02")).Rows),
            Assert.Single((await planner.OperationAsync("OP02")).Rows));

        Assert.Equal(Now.AddMinutes(-605), known.At("ArrivedAt"), TimeSpan.FromMilliseconds(1));
        Assert.Equal(Now.AddMinutes(-600), known.At("StartedAt"), TimeSpan.FromMilliseconds(1));
        Assert.Equal(("NoRight", "NoRight"), (seen.Gap("ArrivedAt"), seen.Gap("StartedAt")));
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null),
            (seen.Cells["ArrivedAt"].GetProperty("at").ValueKind, seen.Cells["StartedAt"].GetProperty("at").ValueKind));

        var listed = Assert.Single(ItemsOf((await planner.TryWorksAsync("OP02", "Works")).Body));
        Assert.True(listed.GetProperty("hidesPerson").GetBoolean());
        Assert.Equal(JsonValueKind.Null, listed.GetProperty("workMinutes").ValueKind);

        Assert.DoesNotContain(
            Hidden, Encoding.UTF8.GetString(await Admin.ReadBytesAsync(Export)), StringComparison.Ordinal);
        Assert.Equal(3, Encoding.UTF8.GetString(await planner.ReadBytesAsync(Export)).Split(Hidden).Length);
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
        // Without the right to plan somebody sees only the own work, so all of it is given to the reader.
        await Organization.ExecuteAsync(
            """
            UPDATE org.work_orders SET assignee_id = $2, status = CASE status WHEN 'Open' THEN 'Assigned' ELSE status END
            WHERE tenant_id = $1
            """,
            Organization.Id, person.Member);
        var reader = person.Client;

        var tasks = (await reader.OperationAsync("OP11")).Rows;

        Assert.Equal(2, tasks.Count);
        Assert.Equal("NoRight", tasks.Single(row => row.Key == work.ToString()).Gap("Cost"));
        Assert.Single((await Admin.OperationAsync("OP02")).Rows);
        Assert.Empty((await reader.OperationAsync("OP02")).Rows);
        var places = (await reader.OperationAsync("OP08")).Rows;
        Assert.NotEmpty(places);
        Assert.All(places, row => Assert.Equal("NoRight", row.Gap("Building")));
        Assert.Equal(Forbidden, (await reader.TryOperationAsync("OP05")).Refusal);
        Assert.Equal(["OP05", "OP06", "V03", "V05", "V07", "A21"], (await reader.ReadAsync("reports/operations")).EnumerateArray()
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
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "report.range"),
            (await Admin.TryOperationAsync("OP01", "&from=2025-01-01&to=2026-03-01")).Refusal);
    }

    /// <summary>The work stays at the former site of its asset, so whoever has only the new site knows nothing of it.</summary>
    [Fact]
    public async Task WorkAtTheFormerSiteOfAnAssetIsInNoViewListOrFileOfTheNewSite()
    {
        var (site, period, team, number) = await MoveAssetWithOpenWorkAsync();
        var reader = await ReadAtAsync("north", (site, Role.FacilityAdmin));

        var waiting = (await reader.OperationAsync("OP05")).Rows;
        Assert.NotEmpty(waiting);
        Assert.DoesNotContain(waiting, row => row.At("FirstDueAt") == At(period));
        Assert.Empty((await reader.OperationAsync("OP06")).Rows);
        Assert.Equal(0, await CountWorksAsync(reader));
        await CheckFilesAsync(reader, isThere: false);

        var known = (await Admin.OperationAsync("OP05")).Rows.Single(row => row.At("FirstDueAt") == At(period));
        Assert.Equal((EmailOf("night"), team, number), (known.Text("Person"), known.Text("Team"), known.Text("Number")));
        Assert.Equal(team, Assert.Single((await Admin.OperationAsync("OP06")).Rows).Text("Team"));
        Assert.Equal(1, await CountWorksAsync(Admin));
        await CheckFilesAsync(Admin, isThere: true);

        async Task CheckFilesAsync(OrganizationClient person, bool isThere)
        {
            foreach (var (view, values) in new[] { ("OP05", new[] { EmailOf("night"), team, number }), ("OP06", [team, number]) })
            {
                var file = Encoding.UTF8.GetString(
                    await person.ReadBytesAsync($"reports/operations/{view}/export?format=Csv&language=en"));
                Assert.All(values, value => Assert.Equal(isThere, file.Contains(value, StringComparison.Ordinal)));
            }
        }

        static async Task<int> CountWorksAsync(OrganizationClient person)
        {
            var works = await person.TryWorksAsync("OP06", "Works");
            Assert.Equal(HttpStatusCode.OK, works.Status);
            return works.Body.GetProperty("total").GetInt32();
        }
    }

    [Fact]
    public async Task ThePersonOfAWorkNeedsTheRightAtTheSiteOfTheWork()
    {
        var (site, period, team, _) = await MoveAssetWithOpenWorkAsync();
        var reader = await ReadAtAsync("both", (site, Role.FacilityAdmin), (Organization.FacilityId, Role.Planner));

        var row = (await reader.OperationAsync("OP05")).Rows.Single(row => row.At("FirstDueAt") == At(period));

        Assert.Equal((team, "NoRight"), (row.Text("Team"), row.Gap("Person")));
    }

    /// <summary>The technician was at the work, without the rules for whoever plans or begins a visit.</summary>
    private Task<object?> VisitAsync(Guid work, DateTimeOffset arrivedAt) => Organization.ExecuteAsync(
        """
        WITH shift AS (
            INSERT INTO org.shifts (id, tenant_id, facility_id, name, start_minute, end_minute, weekdays, is_active,
                created_at, version)
            VALUES (gen_random_uuid(), $1, $2, 'Visits', 480, 960, ARRAY[1], true, now(), 1) RETURNING id),
        booking AS (
            INSERT INTO org.bookings (id, tenant_id, work_order_id, membership_id, shift_id, shift_on, starts_at, ends_at,
                is_automatic, created_by, created_at, version)
            SELECT gen_random_uuid(), $1, $3, $4, shift.id, current_date, $5, $5 + interval '1 hour', false,
                gen_random_uuid(), now(), 1
            FROM shift RETURNING id)
        INSERT INTO org.visits (id, tenant_id, booking_id, arrived_at, created_by, created_at, version)
        SELECT gen_random_uuid(), $1, booking.id, $5, gen_random_uuid(), now(), 1 FROM booking
        """,
        Organization.Id, Organization.FacilityId, work, Member, arrivedAt);

    /// <summary>The pump goes to another site, while a team of the first one still has the work of a moved period.</summary>
    private async Task<(Guid Site, DateOnly Period, string Team, string Number)> MoveAssetWithOpenWorkAsync()
    {
        var plan = await PlanAsync(Daily() with { StartsOn = Text(Today.AddDays(2)), WarningDays = 1 });
        await GoToAsync(At(Today.AddDays(1), Noon));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        var period = Today.AddDays(1);
        await SucceedAsync(MoveAsync(plan, period, period, Noon));

        var night = await SignInAsync("night", Role.Technician);
        var team = await CreateTeamAsync(night.Member);
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET status = 'Assigned', assignee_id = $2, team_id = $3, department_id = NULL WHERE id = $1",
            work, night.Member, team);
        var site = await Admin.AddFacilityAsync("NORTH");
        await Organization.ExecuteAsync("UPDATE org.assets SET facility_id = $1 WHERE id = $2", site, Pump);
        return (site, period,
            (string)(await Organization.ExecuteAsync("SELECT name FROM org.teams WHERE id = $1", team))!,
            (await Admin.ReadAsync($"work-orders/{work}")).GetProperty("number").GetString()!);
    }

    private async Task<OrganizationClient> ReadAtAsync(string name, params (Guid Site, Role Role)[] roles)
    {
        var person = await SignInAsync(name, Role.Planner);
        await Organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", person.Member);
        foreach (var (site, role) in roles)
        {
            await Organization.GrantAsync(person.Member, site, role);
        }

        return new OrganizationClient(await Api.SignInAsync(Organization, person.Email), Organization);
    }
}
