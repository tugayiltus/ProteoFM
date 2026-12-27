using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class CallCentreTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private const string Dispatcher = "dispatcher";
    private const int Worked = 10;
    private static readonly TimeSpan Overdue = TimeSpan.FromMinutes(25);

    [Fact]
    public async Task TheListTellsACallFromARequestOfADepartmentAndOfThePortal()
    {
        var department = await AddDepartmentAsync();
        var call = await TakeCallAsync(Telephone);
        var asked = await TakeCallAsync(Telephone with { Channel = "Department", Department = department });
        var request = await RequestAsync((await SignInAsync("requester", Role.Requester)).Client);
        await AddWorkAsync();

        // A request that waits for its approval is no work yet.
        Assert.Equal([asked, call], await ListedAsync(Planner));
        await ApproveAsync(request);

        var rows = ItemsOf(await Planner.ReadAsync("service-calls"));

        Assert.Equal(
            [(request, "Portal"), (asked, "Department"), (call, "Phone")],
            rows.Select(row => (WorkOf(row), TextOf(row, "source")!)));
        Assert.Equal("Operating rooms", TextOf(rows[1], "callerDepartment"));
        Assert.All(rows, row => Assert.False(string.IsNullOrEmpty(TextOf(row, "openedByName"))));
        Assert.Equal([call], await ListedAsync(Planner, "?source=Phone"));
        Assert.Equal([asked], await ListedAsync(Planner, "?source=Department"));
        Assert.Equal([request], await ListedAsync(Planner, "?source=Portal"));
        Assert.Equal([asked], await ListedAsync(Planner, $"?callerDepartmentId={department}"));
    }

    [Fact]
    public async Task TheFiltersAndTheSearchWorkTogether()
    {
        var first = await TakeCallAsync(Telephone with { Assignee = Member });
        var second = await TakeCallAsync(Telephone with { CallerName = "Kim Lee", Document = "X-9", Title = "Door" });

        Assert.Equal([second], await ListedAsync(Planner, "?search=kim"));
        Assert.Equal([second], await ListedAsync(Planner, "?search=x-9"));
        Assert.Equal([second], await ListedAsync(Planner, "?search=door"));
        Assert.Equal([first], await ListedAsync(Planner, $"?assigneeId={Member}"));
        Assert.Equal([first], await ListedAsync(Planner, "?status=Assigned&priority=High&source=Phone"));
        Assert.Empty(await ListedAsync(Planner, "?search=kim&status=Assigned"));
        // The telephone number is not a way to find a person.
        Assert.Empty(await ListedAsync(Planner, $"?search={Phone[1..]}"));
        var page = await Planner.ReadAsync("service-calls?page=2&pageSize=1");
        Assert.Equal((first, 2), (WorkOf(Assert.Single(ItemsOf(page))), page.GetProperty("total").GetInt32()));
        Assert.Equal(["source"], (await Planner.GetAsync("service-calls?source=99")).Fields);
    }

    [Fact]
    public async Task TheDelayIsCountedFromTheTarget()
    {
        var call = await TakeCallAsync(Telephone);
        Assert.True(IsEmpty(await RowAsync(call), "lateMinutes"));

        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET due_at = $2 WHERE id = $1", call, Api.Clock.GetUtcNow() - Overdue);

        Assert.InRange((await RowAsync(call)).GetProperty("lateMinutes").GetInt32(), 25, 26);
    }

    [Fact]
    public async Task ANewAssignmentNeedsAReasonAndKeepsIt()
    {
        var other = await SignInAsync("other", Role.Technician);
        var call = await TakeCallAsync(Telephone with { Assignee = Member });

        var silent = await CallStepAsync(
            call, "reassign", version => new { version, assigneeId = other.Member, reason = " " });
        Assert.Equal(["reason"], silent.Fields);
        Assert.Equal(Member, AssigneeOf(await ReadWorkAsync(call)));

        var given = await CallStepAsync(
            call, "reassign", version => new { version, assigneeId = other.Member, reason = "Closer to the site." });

        Assert.Equal(HttpStatusCode.OK, given.Status);
        Assert.Equal(other.Member, AssigneeOf(await ReadWorkAsync(call)));
        var comment = Assert.Single(ItemsOf(await Planner.ReadAsync($"work-orders/{call}/comments")));
        Assert.Equal("Closer to the site.", TextOf(comment, "text"));
    }

    [Fact]
    public async Task ARefusedAssignmentKeepsNoReason()
    {
        var call = await TakeCallAsync(Telephone with { Assignee = Member });

        var refused = await CallStepAsync(
            call, "reassign", version => new { version, assigneeId = Guid.NewGuid(), reason = "Closer." });

        Assert.NotEqual(HttpStatusCode.OK, refused.Status);
        Assert.Empty(ItemsOf(await Planner.ReadAsync($"work-orders/{call}/comments")));
    }

    [Fact]
    public async Task TheDispatcherHoldsAndContinuesWithoutTouchingTheOldTime()
    {
        var call = await TakeCallAsync(Telephone with { Assignee = Member });
        Assert.Equal(
            WrongStatus,
            (await CallStepAsync(call, "hold", version => new { version, reason = "Access" })).Refusal);
        await ActAsync(Technician, call, "start");
        Assert.Equal(WrongStatus, (await CallStepAsync(call, "continue", version => new { version })).Refusal);
        Api.Clock.Advance(TimeSpan.FromMinutes(Worked));

        var held = await CallStepAsync(call, "hold", version => new { version, reason = "Access" });

        Assert.Equal("OnHold", TextOf(held.Body.GetProperty("work"), "status"));
        Assert.True(held.Body.GetProperty("canContinue").GetBoolean());
        Assert.Equal([Worked], await MinutesAsync(call));
        Assert.Equal(
            ["note"], (await CallStepAsync(call, "hold", version => new { version, reason = "Other" })).Fields);

        var goesOn = await CallStepAsync(call, "continue", version => new { version });

        Assert.Equal("InProgress", TextOf(goesOn.Body.GetProperty("work"), "status"));
        Assert.Equal([Worked], await MinutesAsync(call));
    }

    /// <summary>M9-E: reopened work goes on with the time that it already has.</summary>
    [Fact]
    public async Task ReopeningKeepsTheOldTime()
    {
        var call = await TakeCallAsync(Telephone with { Assignee = Member });
        await ActAsync(Technician, call, "start");
        Api.Clock.Advance(TimeSpan.FromMinutes(Worked));
        await ActAsync(Technician, call, "submit", version => new { version, solution = "New bulb." });
        await ActAsync(Planner, call, "close");
        var before = await EntriesAsync(call);

        var silent = await Planner.PostAsync(
            $"work-orders/{call}/reopen", new { version = await WorkVersionAsync(call), reason = " " });
        Assert.Equal(["reason"], silent.Fields);
        await ActAsync(Planner, call, "reopen", version => new { version, reason = "It is dark again." });

        Assert.Equal(before, await EntriesAsync(call));
        Assert.Equal([Worked], await MinutesAsync(call));
        Assert.Equal(call, WorkOf(await RowAsync(call)));
    }

    /// <summary>M9-E: the number stands in the opened call only.</summary>
    [Fact]
    public async Task TheTelephoneNumberStandsInNoListReportOrExport()
    {
        await SignInAsync(Dispatcher, Role.Planner);
        await TakeCallAsync(Telephone);
        var number = Phone[1..];

        foreach (var path in new[] { "service-calls", "work-orders", "reports/work-orders", "activities" })
        {
            Assert.DoesNotContain(number, (await Planner.ReadAsync(path)).GetRawText(), StringComparison.Ordinal);
        }

        var csv = Encoding.UTF8.GetString(await DownloadAsync("service-calls/export?format=Csv", Dispatcher));
        Assert.Contains(Caller, csv, StringComparison.Ordinal);
        Assert.DoesNotContain(number, csv, StringComparison.Ordinal);
        Assert.DoesNotContain(
            number, Encoding.UTF8.GetString(await DownloadAsync("reports/work-orders/export?format=Csv", Dispatcher)),
            StringComparison.Ordinal);
        using var book = new ZipArchive(new MemoryStream(await DownloadAsync("service-calls/export?format=Xlsx", Dispatcher)));
        foreach (var part in book.Entries)
        {
            using var reader = new StreamReader(await part.OpenAsync(Token));
            Assert.DoesNotContain(number, await reader.ReadToEndAsync(Token), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheFileHasTheRowsOfTheList()
    {
        await TakeCallAsync(Telephone);
        await TakeCallAsync(Telephone with { Channel = "Email", Title = "Door is stuck" });
        await TakeCallAsync(Telephone with { Site = await Admin.AddFacilityAsync("OTHER"), Title = "Not for this file" });
        await SignInAsync(Dispatcher, Role.Planner);

        var all = await LinesAsync("");
        var mails = await LinesAsync("&source=Email");

        Assert.Equal(3, all.Length);
        Assert.StartsWith("Number;Source;", all[0], StringComparison.Ordinal);
        Assert.DoesNotContain(all, line => line.Contains("Not for this file", StringComparison.Ordinal));
        Assert.Contains("Door is stuck", Assert.Single(mails[1..]), StringComparison.Ordinal);
        Assert.Equal(Forbidden, (await Technician.GetAsync("service-calls/export?format=Csv")).Refusal);
        Assert.Equal(["format"], (await Planner.GetAsync("service-calls/export?format=99")).Fields);
    }

    private async Task ApproveAsync(Guid request)
    {
        var approved = await Planner.PostAsync($"work-orders/{request}/approve", new
        {
            version = await WorkVersionAsync(request),
            workTypeId = WorkType,
            priority = "High",
            assignment = new { assigneeId = (Guid?)null },
        });
        Assert.True(approved.Status == HttpStatusCode.OK, $"approve: {approved.Status} {approved.Body}");
    }

    private async Task<JsonElement> RowAsync(Guid call) =>
        ItemsOf(await Planner.ReadAsync("service-calls")).Single(row => WorkOf(row) == call);

    private async Task<string> EntriesAsync(Guid call) =>
        (await Planner.ReadAsync($"work-orders/{call}/time-entries")).GetProperty("items").GetRawText();

    private async Task<IEnumerable<int>> MinutesAsync(Guid call) =>
        ItemsOf(await Planner.ReadAsync($"work-orders/{call}/time-entries"))
            .Select(row => row.GetProperty("minutes").GetInt32());

    private async Task<string[]> LinesAsync(string filter) =>
        Encoding.UTF8.GetString(await DownloadAsync(string.Create(
            CultureInfo.InvariantCulture, $"service-calls/export?format=Csv&language=en{filter}"), Dispatcher))
            .TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

    private async Task<byte[]> DownloadAsync(string path, string person)
    {
        using var browser = await Api.SignInAsync(Organization, EmailOf(person));
        using var response = await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/{path}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(Token);
    }
}
