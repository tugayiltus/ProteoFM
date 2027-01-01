using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml.Linq;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(RunsAlone))]
public sealed class ReportTests(DatabaseFixture database) : ReportTestBase(database)
{
    private const string Report = "reports/work-orders";
    private const int LargestExport = 10_000;
    private const string TooLarge = "report.export_too_large";

    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task TheCardTheListTheReportAndTheFileHoldTheSameRecords()
    {
        var site = await AddSiteAsync("FAR");
        var before = await AddWorkAsync(site, "Before");
        var after = await AddWorkAsync(site, "After");
        await CloseAtAsync(before, Midnight.AddSeconds(-1));
        await CloseAtAsync(after, Midnight);
        var query = $"facilityId={site}&measure=Completed&today=true";

        var card = await Admin.ReadAsync($"work-orders/summary?facilityId={site}&today=true");
        var list = await Admin.ReadAsync($"work-orders?{query}");
        var report = await Admin.ReadAsync($"{Report}?{query}");
        var lines = Lines(await ExportAsync($"format=Csv&{query}"));

        Assert.Equal(1, Number(card, "completed"));
        Assert.Equal([after], Ids(list));
        Assert.Equal([after], Ids(report.GetProperty("rows")));
        Assert.Equal(1, Number(report.GetProperty("totals"), "total"));
        Assert.Contains("After", Assert.Single(lines.Skip(1)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WorkThatIsOpenAndOverdueCountsOnceInTheTotal()
    {
        var late = await CreateAsync(Member);
        await CreateAsync();
        await SetDueAsync(late, Now.AddHours(-1));

        var report = await Admin.ReadAsync(Report);
        var totals = report.GetProperty("totals");
        var persons = report.GetProperty("byPerson").EnumerateArray().ToList();

        Assert.Equal(2, Number(totals, "total"));
        Assert.Equal(2, Number(totals, "open"));
        Assert.Equal(1, Number(totals, "overdue"));
        Assert.Equal(2, Number(report.GetProperty("rows"), "total"));
        Assert.Equal(2, persons.Sum(group => Number(group, "total")));
        var own = Assert.Single(persons, group => group.GetProperty("id").GetString() == Member.ToString());
        Assert.Equal(1, Number(own, "overdue"));
        Assert.Equal(2, Assert.Single(report.GetProperty("byTeam").EnumerateArray()).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ClosedWorkShowsWhetherItsTargetsWereKept()
    {
        await PublishAsync(resolution: 60);
        var kept = await CreateAsync(Member);
        await DeliverAsync(kept);
        await MoveAsync(Admin, kept, "close", version => new { version });
        var missed = await CreateAsync(Member);
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await DeliverAsync(missed);
        await MoveAsync(Admin, missed, "close", version => new { version });

        var sla = (await Admin.ReadAsync(Report)).GetProperty("totals").GetProperty("sla");

        Assert.Equal(2, Number(sla, "resolutionEligible"));
        Assert.Equal(1, Number(sla, "resolutionMet"));
        Assert.Equal(2, Number(sla, "responseEligible"));
        Assert.Equal(2, Number(sla, "responseMet"));
    }

    [Fact]
    public async Task TheWorkingTimeOfTheTotalIsTheSumOfTheRecords()
    {
        foreach (var minutes in new[] { 25, 10 })
        {
            var id = await CreateAsync(Member);
            await MoveAsync(Technician, id, "start", version => new { version });
            Api.Clock.Advance(TimeSpan.FromMinutes(minutes));
            await MoveAsync(Technician, id, "submit", version => new { version, solution = "New seal." });
        }

        var report = await Admin.ReadAsync(Report);
        var rows = report.GetProperty("rows").GetProperty("items").EnumerateArray();

        Assert.Equal([10, 25], rows.Select(row => Number(row, "workMinutes")).Order());
        Assert.Equal(35, Number(report.GetProperty("totals"), "workMinutes"));
    }

    [Fact]
    public async Task ReportsAndFilesNeedTheirRight()
    {
        Assert.Equal(Forbidden, Of(await Technician.GetAsync(Report)));
        Assert.Equal(Forbidden, Of(await Technician.GetAsync($"{Report}/export?format=Csv")));
    }

    [Fact]
    public async Task ARightThatIsTakenAwayClosesEveryWayAtOnce()
    {
        var id = await CreateAsync();
        var planner = await AddPersonAsync("planner", Role.Planner);
        Assert.Equal(1, Number((await planner.ReadAsync(Report)).GetProperty("totals"), "total"));

        await ChangeRoleAsync("planner", Role.Requester);

        var page = await planner.ReadAsync("dashboard");
        Assert.DoesNotContain(
            page.GetProperty("shortcuts").EnumerateArray(), name => name.GetString() is "Reports" or "AllWork");
        Assert.Null(page.GetProperty("summary").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync("work-orders/summary")).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await planner.GetAsync($"work-orders/{id}")).Status);
        Assert.Equal(Forbidden, Of(await planner.GetAsync(Report)));
        Assert.Equal(Forbidden, Of(await planner.GetAsync($"{Report}/export?format=Xlsx")));
    }

    [Fact]
    public async Task AReportStaysInsideTheSitesOfThePerson()
    {
        var here = await CreateAsync();
        await AddWorkAsync(await Admin.AddFacilityAsync("OTHER"));
        var planner = await AddPersonAsync("planner", Role.Planner);

        Assert.Equal([here], Ids((await planner.ReadAsync(Report)).GetProperty("rows")));
    }

    [Fact]
    public async Task AFileNamesOnlyWhatThePersonMayRead()
    {
        var site = await AddSiteAsync("SECRET-SITE");
        var team = (await Admin.PostAsync("teams", new { facilityId = site, name = "SECRET-TEAM" })).Id;
        var person = await Admin.AddMemberAsync("secret", Role.Technician);
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET facility_id = $2 WHERE membership_id = $1", person, site);
        var planner = $"planner@{Organization.Slug}.test";
        await Organization.AddMemberAsync(planner, Role.Planner);
        var query = $"format=Xlsx&language=en&facilityId={site}&teamId={team}&assigneeId={person}";

        var own = Filters(await ExportAsync(query));
        var foreign = Filters(await ExportAsync(query, planner));
        var worker = Filters(await ExportAsync($"format=Xlsx&language=en&assigneeId={Member}", planner));

        Assert.Equal("SECRET-SITE", own["Site"]);
        Assert.Equal("SECRET-TEAM", own["Team"]);
        Assert.StartsWith("secret@", own["Person"], StringComparison.Ordinal);
        Assert.Equal(site.ToString(), foreign["Site"]);
        Assert.Equal(team.ToString(), foreign["Team"]);
        Assert.Equal(person.ToString(), foreign["Person"]);
        Assert.NotEqual(Member.ToString(), worker["Person"]);
    }

    [Fact]
    public async Task ARequestThatNeverWasApprovedIsInNoFigureOfAReport()
    {
        var (_, _, cancelled) = await EndRequestsAsync();

        foreach (var period in new[] { string.Empty, "today=true" })
        {
            var report = await Admin.ReadAsync($"{Report}?{period}");
            var lines = Lines(await ExportAsync($"format=Csv&{period}"));

            Assert.Equal([cancelled], Ids(report.GetProperty("rows")));
            Assert.Equal(1, Number(report.GetProperty("totals"), "total"));
            Assert.Equal(1, Number(report.GetProperty("totals"), "cancelled"));
            Assert.Contains("Cancelled", Assert.Single(lines.Skip(1)), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task EveryStateThatThePageOffersFindsItsWork()
    {
        string[] states =
        [
            "Open", "Assigned", "Viewed", "InProgress", "OnHold", "Postponed", "PendingReview", "Closed", "Cancelled",
        ];
        var work = new Dictionary<string, Guid>();
        foreach (var state in states)
        {
            var id = work[state] = await AddWorkAsync(Organization.FacilityId, state);
            await Organization.ExecuteAsync(
                "UPDATE org.work_orders SET status = $2, "
                + "assignee_id = CASE WHEN $2 = 'Open' THEN NULL ELSE $3::uuid END, "
                + "postponed_until = CASE WHEN $2 = 'Postponed' THEN now() + interval '1 day' END, "
                + "solution = CASE WHEN $2 = 'PendingReview' THEN 'Done.' END, "
                + "submitted_by = CASE WHEN $2 = 'PendingReview' THEN $3::uuid END, "
                + "submitted_at = CASE WHEN $2 = 'PendingReview' THEN now() END, "
                + "closed_at = CASE WHEN $2 = 'Closed' THEN now() END WHERE id = $1",
                id, state, Member);
        }

        foreach (var state in states)
        {
            var report = await Admin.ReadAsync($"{Report}?status={state}");

            Assert.Equal([work[state]], Ids(report.GetProperty("rows")));
            Assert.Equal(1, Number(report.GetProperty("totals"), "total"));
        }
    }

    [Fact]
    public async Task APeriodWithoutWorkIsEmptyAndNotAnError()
    {
        await CreateAsync();
        const string Period = "from=2001-01-01&to=2001-01-01";

        var report = await Admin.ReadAsync($"{Report}?{Period}");
        var totals = report.GetProperty("totals");

        Assert.Equal(0, Number(totals, "total"));
        Assert.Equal(0, Number(totals, "workMinutes"));
        Assert.Equal(0, Number(totals.GetProperty("sla"), "resolutionEligible"));
        Assert.Equal(0, Number(totals.GetProperty("repairTime"), "count"));
        Assert.Null(totals.GetProperty("repairTime").GetProperty("averageHours").GetString());
        Assert.Empty(Ids(report.GetProperty("rows")));
        Assert.Equal(0, report.GetProperty("byTeam").GetArrayLength());
        Assert.Single(Lines(await ExportAsync($"format=Csv&{Period}")));
    }

    [Fact]
    public async Task TheNameOfAFileHasTheDayOfItsSiteOrOfTheOrganization()
    {
        // One of the two is always on another day than UTC.
        const string West = "Pacific/Pago_Pago";
        const string East = "Pacific/Kiritimati";
        var (zone, otherZone) = Now.Hour < 10 ? (West, East) : (East, West);
        var site = await AddSiteAsync("FAR", zone);

        using var one = await DownloadAsync($"format=Csv&facilityId={site}");
        using var all = await DownloadAsync("format=Csv");
        await SetZoneAsync(otherZone);
        using var siteFirst = await DownloadAsync($"format=Csv&facilityId={site}");
        await SetZoneAsync(zone);
        using var organization = await DownloadAsync("format=Csv");

        Assert.Equal(NameIn(zone), NameOf(one));
        Assert.Equal($"work-orders-{Now:yyyy-MM-dd}.csv", NameOf(all));
        Assert.Equal(NameIn(zone), NameOf(siteFirst));
        Assert.Equal(NameIn(zone), NameOf(organization));

        Task<object?> SetZoneAsync(string name) => Organization.ExecuteAsync(
            "UPDATE platform.tenants SET time_zone = $2 WHERE id = $1", Organization.Id, name);
        string NameIn(string name) =>
            $"work-orders-{TimeZoneInfo.ConvertTime(Now, TimeZoneInfo.FindSystemTimeZoneById(name)):yyyy-MM-dd}.csv";
    }

    [Theory]
    [InlineData("?measure=99", "measure")]
    [InlineData("?status=99", "status")]
    [InlineData("/export?format=99", "format")]
    public async Task AnUnknownNumberForANameIsRefused(string query, string field)
    {
        var refused = await Admin.GetAsync($"{Report}{query}");

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal([field], refused.Fields);
    }

    [Fact]
    public async Task ACsvIsSafeToOpen()
    {
        await AddWorkAsync(Organization.FacilityId, "=1+1");

        using var response = await DownloadAsync("format=Csv&language=tr");
        var file = await response.Content.ReadAsByteArrayAsync(Token);

        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.EndsWith(".csv", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'), StringComparison.Ordinal);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal([0xEF, 0xBB, 0xBF], file[..3]);
        Assert.StartsWith("Numara;Durum;", Lines(file)[0], StringComparison.Ordinal);
        Assert.Contains(";'=1+1;", Lines(file)[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnXlsxHasTypedCellsAndNamesItsFilters()
    {
        await AddWorkAsync(Organization.FacilityId, "=1+1", "High");
        await AddWorkAsync(Organization.FacilityId, "Fan");

        var file = await ExportAsync("format=Xlsx&priority=High&language=en");
        var rows = Read(file, "sheet1");
        var filters = Filters(file);

        Assert.Equal(2, rows.Count);
        Assert.Equal("=1+1", Assert.Single(rows[1], cell => cell.Value == "=1+1").Value);
        Assert.Contains(rows[1], cell => cell.Attribute("s")?.Value == "1" && cell.Attribute("t") is null);
        Assert.Equal("0", rows[1][^1].Element(Main + "v")?.Value);
        Assert.Equal("1", filters["Records"]);
        Assert.Equal("High", filters["Priority"]);
        Assert.Equal("All", filters["Site"]);
    }

    [Fact]
    public async Task MoreThanTenThousandRecordsNeedAFilter()
    {
        var id = await CreateAsync();
        await CopyAsync(id, 1, LargestExport - 1);
        Assert.Equal(LargestExport + 1, Lines(await ExportAsync("format=Csv")).Length);

        await CopyAsync(id, LargestExport, LargestExport);

        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, TooLarge), Of(await Admin.GetAsync($"{Report}/export?format=Csv")));
        Assert.Equal(LargestExport + 1, Number((await Admin.ReadAsync(Report)).GetProperty("totals"), "total"));
    }

    [Fact]
    public async Task AnUnknownLanguageIsRefused()
    {
        var refused = await Admin.GetAsync($"{Report}/export?format=Csv&language=xx");

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["language"], refused.Fields);
    }

    [Fact]
    public async Task TwoOrganizationsNeverSeeEachOther()
    {
        await CreateAsync();
        var other = await TestOrganization.CreateAsync(Database);
        var browser = await Api.SignInAsync(other);
        var stranger = new OrganizationClient(browser, other);

        using var file = await browser.GetAsync($"/api/v1/orgs/{other.Id}/{Report}/export?format=Csv&language=en");
        var foreign = await stranger.ReadAsync($"{Report}?facilityId={Organization.FacilityId}");

        Assert.Equal(0, Number((await stranger.ReadAsync(Report)).GetProperty("totals"), "total"));
        Assert.Equal(0, Number(foreign.GetProperty("totals"), "total"));
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.StartsWith(
            "Number;Status;", Assert.Single(Lines(await file.Content.ReadAsByteArrayAsync(Token))), StringComparison.Ordinal);
    }

    private async Task<HttpResponseMessage> DownloadAsync(string query, string? email = null)
    {
        using var browser = email is null
            ? await Api.SignInAsync(Organization)
            : await Api.SignInAsync(Organization, email);
        return await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/{Report}/export?{query}");
    }

    private async Task<byte[]> ExportAsync(string query, string? email = null)
    {
        using var response = await DownloadAsync(query, email);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(Token);
    }

    private Task<object?> CopyAsync(Guid id, int first, int last) => Organization.ExecuteAsync(
        "INSERT INTO org.work_orders SELECT copy.* FROM org.work_orders source "
        + "CROSS JOIN generate_series($2, $3) number "
        + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object("
        + "'id', gen_random_uuid(), 'sequence', source.sequence + number)) copy WHERE source.id = $1",
        id, first, last);

    private static string? NameOf(HttpResponseMessage file) =>
        file.Content.Headers.ContentDisposition?.FileName?.Trim('"');

    private static Dictionary<string, string> Filters(byte[] file) =>
        Read(file, "sheet2").ToDictionary(row => row[0].Value, row => row[1].Value);

    private static string[] Lines(byte[] file) =>
        Encoding.UTF8.GetString(file[3..]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private static List<List<XElement>> Read(byte[] file, string sheet)
    {
        using var archive = new ZipArchive(new MemoryStream(file));
        using var stream = archive.GetEntry($"xl/worksheets/{sheet}.xml")!.Open();
        return [.. XDocument.Load(stream).Descendants(Main + "row").Select(row => row.Elements().ToList())];
    }
}
