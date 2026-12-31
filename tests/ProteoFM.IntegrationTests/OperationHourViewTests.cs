using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>V01: what comes in each hour, what is worked on in it, and how many people the shifts have.</summary>
public sealed class OperationHourViewTests(DatabaseFixture database) : OperationTestBase(database)
{
    private const int Ten = 10 * 60;
    private const int Twelve = 12 * 60;
    private const int HoursInDay = 24;

    private DateOnly Yesterday => Today.AddDays(-1);

    [Fact]
    public async Task TheHourOfTheRequestStandsApartFromTheHourOfTheWork()
    {
        var request = await RequestAsync(Admin);
        await PlaceAsync(request, At(Yesterday, (8 * 60) + 15));
        var work = await AddWorkAsync();
        await PlaceAsync(work, At(Yesterday, (8 * 60) + 45));
        await SpendAtAsync(work, Member, At(Yesterday, Ten + 30), 60);

        var view = await Admin.OperationAsync("V01", On(Yesterday));

        Assert.Equal(HoursInDay, view.Rows.Count);
        Assert.Equal((1m, 1m, 0m, null), FiguresOf(HourOf(view, 8)));
        Assert.Equal("NoTime", HourOf(view, 8).Gap("NetMinutes"));
        Assert.Equal((0m, 0m, 1m, 30m), FiguresOf(HourOf(view, 10)));
        Assert.Equal((0m, 0m, 1m, 30m), FiguresOf(HourOf(view, 11)));
        // The work stands in two hours and is still one work.
        Assert.Equal((1m, 1m, 1m, 60m), FiguresOf(view.Totals));
    }

    [Fact]
    public async Task EachSiteKeepsItsOwnHours()
    {
        var berlin = await AddSiteAsync("Europe/Berlin");
        var moment = At(Yesterday, Twelve);
        await PlaceAsync(await AddWorkAsync(), moment);
        await PlaceAsync(await AddWorkAsync(new { facilityId = berlin }), moment);
        var hourThere = TimeZoneInfo.ConvertTime(moment, TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin")).Hour;

        var view = await Admin.OperationAsync("V01", On(Yesterday));

        Assert.Equal(
            new[] { $"{Organization.FacilityId}|12", $"{berlin}|{hourThere}" }.Order(),
            view.Rows.Where(row => row.Value("Opened") > 0).Select(row => row.Key).Order());
        Assert.Equal(2m, view.Totals.Value("Opened"));
    }

    [Fact]
    public async Task ADayThatLosesAnHourHasNothingInIt()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
        var berlin = await AddSiteAsync("Europe/Berlin");
        await Organization.GrantAsync(Member, berlin, Role.Technician);
        var day = Yesterday;
        while (zone.GetUtcOffset(At(day, 0)) >= zone.GetUtcOffset(At(day.AddDays(1), 0)))
        {
            day = day.AddDays(-1);
        }

        // From half past one until half past three by the clock of Berlin, which is one hour.
        var work = await AddWorkAsync(new { facilityId = berlin });
        await PlaceAsync(work, At(day, 30));
        await SpendAtAsync(work, Member, At(day, 30), 60);
        await AddShiftAsync(berlin, 0, 6 * 60, Member);

        var view = await Admin.OperationAsync("V01", $"{On(day)}&facilityId={berlin}");

        Assert.Equal([1, 3], view.Rows.Where(row => row.Value("Worked") > 0).Select(row => (int)row.Value("Hour")!));
        Assert.Equal(
            [60m, 60m, 0m, 60m, 60m, 60m, 0m], view.Rows.Take(7).Select(row => row.Value("CapacityMinutes")));
        Assert.Equal((60m, 5 * 60m), (view.Totals.Value("NetMinutes"), view.Totals.Value("CapacityMinutes")));
    }

    [Fact]
    public async Task TheCapacityCountsAPersonOnceAndNotWhileAway()
    {
        await AddShiftAsync(Organization.FacilityId, Ten, Twelve, Member);
        await AddShiftAsync(Organization.FacilityId, Ten + 30, Twelve + 60, Member);
        await AddAbsenceAsync(At(Yesterday, Ten), At(Yesterday, Ten + 15));

        var view = await Admin.OperationAsync("V01", On(Yesterday));

        Assert.Equal(
            (45m, 60m, 60m, 0m),
            (HourOf(view, 10).Value("CapacityMinutes"), HourOf(view, 11).Value("CapacityMinutes"),
                HourOf(view, 12).Value("CapacityMinutes"), HourOf(view, 13).Value("CapacityMinutes")));
        Assert.Equal("Shift 600, Shift 630", HourOf(view, 11).Text("Shift"));
        Assert.Null(HourOf(view, 13).Text("Shift"));
        Assert.Equal(165m, view.Totals.Value("CapacityMinutes"));
    }

    [Fact]
    public async Task AShiftWhoseOnlyPersonIsAwayKeepsItsNameAndHasNoCapacity()
    {
        await AddShiftAsync(Organization.FacilityId, Ten, Twelve, Member);
        await AddAbsenceAsync(At(Yesterday, Ten), At(Yesterday, Twelve));

        var view = await Admin.OperationAsync("V01", On(Yesterday));

        Assert.All([HourOf(view, 10), HourOf(view, 11)], row => Assert.Equal(
            ("Shift 600", 0m), (row.Text("Shift"), row.Value("CapacityMinutes"))));
        Assert.Null(HourOf(view, 12).Text("Shift"));
        Assert.Equal(0m, view.Totals.Value("CapacityMinutes"));
    }

    [Fact]
    public async Task FewPeopleAreNotToldByTheirHours()
    {
        var work = await AddWorkAsync();
        await PlaceAsync(work, At(Yesterday, Ten));
        await SpendAtAsync(work, Member, At(Yesterday, Ten), 60);
        await AddShiftAsync(Organization.FacilityId, Ten, Twelve, Member);
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var person = await SignInAsync("reader", Role.Requester);
        await GiveOwnRoleAsync(person, "Reader", "ViewReports", "ViewWorkOrders");
        await GiveWorkAsync(person.Member, work);

        var planned = await planner.OperationAsync("V01", On(Yesterday));
        var read = await person.Client.OperationAsync("V01", On(Yesterday));

        Assert.All([HourOf(planned, 10), planned.Totals, HourOf(read, 10), read.Totals], row => Assert.Equal(
            ("FewPersons", "FewPersons"), (row.Gap("Worked"), row.Gap("NetMinutes"))));
        Assert.Equal(60m, HourOf(planned, 10).Value("CapacityMinutes"));
        Assert.Equal(("NoRight", "NoRight"), (HourOf(read, 10).Gap("CapacityMinutes"), HourOf(read, 10).Gap("Shift")));
        Assert.Equal(1m, HourOf(read, 10).Value("Opened"));
    }

    [Fact]
    public async Task WithoutWorkEveryHourIsThereAndEmpty()
    {
        var view = await Admin.OperationAsync("V01", On(Yesterday));

        Assert.Equal(Enumerable.Range(0, HoursInDay), view.Rows.Select(row => (int)row.Value("Hour")!));
        Assert.All(view.Rows, row => Assert.Equal((0m, 0m, 0m, null), FiguresOf(row)));
        Assert.All(view.Rows, row => Assert.Equal("NotKept", row.Gap("CapacityMinutes")));
    }

    private static string On(DateOnly day) => $"&from={Text(day)}&to={Text(day)}";

    private static OperationSheetRow HourOf(OperationSheet view, int hour) =>
        view.Rows.Single(row => row.Value("Hour") == hour);

    private static (decimal? Requests, decimal? Opened, decimal? Worked, decimal? NetMinutes) FiguresOf(
        OperationSheetRow row) =>
        (row.Value("Requests"), row.Value("Opened"), row.Value("Worked"), row.Value("NetMinutes"));

    /// <summary>Written into the table, because the server takes no absence that is over.</summary>
    private async Task AddAbsenceAsync(DateTimeOffset start, DateTimeOffset end) => await Organization.ExecuteAsync(
        """
        INSERT INTO org.absences (tenant_id, id, membership_id, starts_at, ends_at, created_at)
        VALUES ($1, gen_random_uuid(), $2, $3, $4, $3)
        """,
        Organization.Id, Member, start, end);

    private async Task AddShiftAsync(Guid facility, int start, int end, params Guid[] members)
    {
        var shift = await SucceedAsync(
            Admin.PostAsync("shifts", new
            {
                facilityId = facility,
                name = $"Shift {start}",
                startMinute = start,
                endMinute = end,
                weekdays = Enumerable.Range(1, 7),
            }),
            System.Net.HttpStatusCode.Created);
        await SetShiftAsync(shift.Id, shift.Version, members);
    }
}
