using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The board, the cards of the departments and the list count the same work.</summary>
public sealed class WorkDistributionTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private const string Distribution = "reports/work-distribution";

    private static readonly string[] Columns =
        ["New", "Read", "Started", "Paused", "Finished", "Cancelled", "Postponed", "InReview"];

    /// <summary>One question for the same days and the same team, asked at the three places.</summary>
    [Fact]
    public async Task TheCardsTheListAndThePeopleAgree()
    {
        var first = await SignInAsync("first", Role.Technician);
        var second = await SignInAsync("second", Role.Technician);
        var team = await CreateTeamAsync(first.Member, second.Member);
        await CreateWorkAsync(first.Member, team);
        await CreateWorkAsync(first.Member, team);
        await CreateWorkAsync(second.Member, team);
        await CreateWorkAsync(team: team);
        await CreateWorkAsync(second.Member);
        await PutIntoDepartmentAsync(await CreateWorkAsync(), "Care");
        await PutIntoDepartmentAsync(await CreateWorkAsync(), "Green");

        foreach (var (filter, total) in new[] { ("today=true", 7), ($"today=true&teamId={team}", 4) })
        {
            var page = await Admin.ReadAsync($"{Distribution}?{filter}");

            Assert.Equal(total, page.GetProperty("total").GetInt32());
            Assert.Equal(total, await TotalAsync(filter));
            Assert.Equal(total, SumOf(page, "people"));
            Assert.Equal(total, SumOf(page, "departments"));
            foreach (var share in SharesOf(page, "people"))
            {
                var whose = share.Id is { } id ? $"assigneeId={id}" : "unassigned=true";
                Assert.Equal(share.Total, await TotalAsync($"{filter}&{whose}"));
            }

            foreach (var share in SharesOf(page, "departments").Where(share => share.Id is not null))
            {
                Assert.Equal(share.Total, await TotalAsync($"{filter}&departmentId={share.Id}"));
            }
        }

        var names = SharesOf(await Admin.ReadAsync(Distribution), "departments").Select(share => share.Name);
        Assert.Equal(["Care", "Green", null], names);
    }

    [Fact]
    public async Task EachColumnOpensItsRecords()
    {
        var person = await SignInAsync("tech", Role.Technician);
        await CreateWorkAsync();
        await ActAsync(person.Client, await CreateWorkAsync(person.Member), "view");
        var paused = await CreateWorkAsync(person.Member);
        await ActAsync(person.Client, paused, "start");
        await HoldAsync(person.Client, paused);
        foreach (var isClosed in new[] { true, false })
        {
            var done = await CreateWorkAsync(person.Member);
            await ActAsync(person.Client, done, "start");
            await ActAsync(person.Client, done, "submit", version => new { version, solution = "New seal." });
            if (isClosed)
            {
                await ActAsync(Admin, done, "close");
            }
        }

        // The last one stays under way: a technician has one running timer.
        await ActAsync(person.Client, await CreateWorkAsync(person.Member), "start");
        await ActAsync(Admin, await CreateWorkAsync(), "cancel", version => new { version, reason = "Not needed." });
        await ActAsync(
            Admin, await CreateWorkAsync(), "postpone",
            version => new { version, until = Api.Clock.GetUtcNow().AddDays(3) });

        var page = await Admin.ReadAsync(Distribution);

        foreach (var column in Columns)
        {
            Assert.Equal(1, CountOf(page, column));
            Assert.Equal(1, await TotalAsync($"today=true&column={column}"));
        }

        Assert.Equal(Columns.Length, page.GetProperty("total").GetInt32());
    }

    /// <summary>A request that waits or was refused is no work, but it does not get lost either.</summary>
    [Fact]
    public async Task ARequestHasACounterOfItsOwn()
    {
        var requester = await SignInAsync("asks", Role.Requester);
        await RequestAsync(requester.Client);
        var refused = await RequestAsync(requester.Client);
        await ActAsync(Admin, refused, "reject", version => new { version, reason = "Not here." });

        var page = await Admin.ReadAsync(Distribution);

        Assert.Equal(0, page.GetProperty("total").GetInt32());
        Assert.Equal(1, page.GetProperty("waitingForApproval").GetInt32());
        Assert.Equal(1, page.GetProperty("rejected").GetInt32());
        Assert.Equal(1, await TotalAsync("today=true&measure=WaitingForApproval"));
        Assert.Equal(1, await TotalAsync("today=true&column=Rejected"));
        Assert.Equal(0, await TotalAsync("from=2000-01-01&to=2000-01-31&column=Rejected"));
    }

    /// <summary>The limits of the list are those of the board, because both read the same rows.</summary>
    [Fact]
    public async Task ALimitByWorkTypeHidesTheWorkFromTheBoard()
    {
        var planner = await SignInAsync("plan", Role.Planner);
        await CreateWorkAsync();
        Assert.Equal(1, (await planner.Client.ReadAsync(Distribution)).GetProperty("total").GetInt32());

        var other = (string)(await Organization.ExecuteAsync(
            "SELECT key FROM org.work_types WHERE tenant_id = $1 AND id <> $2 ORDER BY key LIMIT 1", Organization.Id,
            WorkType))!;
        await LimitToAsync(planner.Member, other);

        var page = await planner.Client.ReadAsync(Distribution);
        Assert.Equal(0, page.GetProperty("total").GetInt32());
        Assert.Equal(0, SumOf(page, "people"));
        Assert.Equal(0, SumOf(page, "departments"));
    }

    [Fact]
    public async Task ATechnicianCountsOnlyWhatTheListShows()
    {
        var person = await SignInAsync("tech", Role.Technician);
        await CreateWorkAsync(person.Member);
        await CreateWorkAsync();

        var page = await person.Client.ReadAsync(Distribution);

        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("waitingForApproval").ValueKind);
    }

    [Fact]
    public async Task PausedWorkGathersNoTime()
    {
        const int Worked = 5;
        var person = await SignInAsync("tech", Role.Technician);
        var id = await CreateWorkAsync(person.Member);
        await ActAsync(person.Client, id, "start");
        Api.Clock.Advance(TimeSpan.FromMinutes(Worked));
        await HoldAsync(person.Client, id);

        Api.Clock.Advance(TimeSpan.FromMinutes(Worked * 2));

        var entry = Assert.Single(ItemsOf(await person.Client.ReadAsync($"work-orders/{id}/time-entries")));
        Assert.Equal(Worked, entry.GetProperty("minutes").GetInt32());
        Assert.Equal(1, CountOf(await Admin.ReadAsync(Distribution), "Paused"));
    }

    private Task<Answer> HoldAsync(OrganizationClient person, Guid id) =>
        ActAsync(person, id, "hold", version => new { version, reason = "Parts", note = "Seal is missing." });

    private static int CountOf(JsonElement page, string column) => page.GetProperty("columns")
        .GetProperty(JsonNamingPolicy.CamelCase.ConvertName(column)).GetInt32();

    private static int SumOf(JsonElement page, string name) => SharesOf(page, name).Sum(share => share.Total);

    private static List<(Guid? Id, string? Name, int Total)> SharesOf(JsonElement page, string name) =>
    [
        .. page.GetProperty(name).EnumerateArray().Select(row => (
            row.GetProperty("id").ValueKind is JsonValueKind.Null ? (Guid?)null : row.GetProperty("id").GetGuid(),
            TextOf(row, "name"), row.GetProperty("total").GetInt32())),
    ];

    private async Task PutIntoDepartmentAsync(Guid work, string name)
    {
        var department = await Admin.PostAsync("departments", new { code = name, name });
        await Admin.PutAsync($"work-orders/{work}/assignment", new { version = 1, departmentId = department.Id });
    }

    private async Task<int> TotalAsync(string filter) =>
        (await Admin.ReadAsync($"work-orders?{filter}")).GetProperty("total").GetInt32();
}
