using System.Net;
using System.Text;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Calls and visits of a sensitive category. Only the people of its team may know of them.</summary>
public sealed class SensitiveFieldServiceTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private const string Secret = "Knife in the locker";
    private const string SecretCaller = "Morgan Vale";
    private const string Outside = "outside";

    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    private Person handler = null!;
    private Person planner = null!;
    private Person colleague = null!;
    private Guid team;

    private Call SecretCall => Telephone with
    {
        Title = Secret,
        CallerName = SecretCaller,
        Point = Gate,
        Category = Category,
    };

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        handler = await SignInAsync("handler", Role.Planner);
        planner = await SignInAsync(Outside, Role.Planner);
        colleague = await SignInAsync("colleague", Role.Technician);
        await AddDayShiftAsync(Member);
        await AddShiftAsync("Second", Eight, Four, colleague.Member);
        team = await CreateTeamAsync(handler.Member, Member);
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, team)).Status);
    }

    /// <summary>The outside planner has every right of a dispatcher at this site, and the administrator at every site.</summary>
    [Fact]
    public async Task APlannerOutsideTheTeamSeesTheCallNowhere()
    {
        var open = await TakeCallAsync(Telephone);
        var call = await TakeCallAsync(SecretCall, handler.Client);
        var planned = await TryPlanAsync(call, person: handler.Client, version: 1);
        Assert.True(planned.Status == HttpStatusCode.Created, $"visit: {planned.Status} {planned.Body}");
        var on = Today;
        await ActAsync(Technician, call, "start");
        await ArriveAsync(planned, PositionNow());

        foreach (var person in new[] { planner.Client, Admin })
        {
            Assert.Equal([open], await ListedAsync(person));
            Assert.Empty(await ListedAsync(person, "?search=morgan"));
            Assert.Equal(1, (await person.ReadAsync("service-calls")).GetProperty("total").GetInt32());
            foreach (var path in new[]
            {
                $"service-calls/{call}", $"visits/{planned.Id}", $"work-orders/{call}/visits",
                $"work-orders/{call}/visit-candidates",
            })
            {
                Assert.Equal(NotFound, (await person.GetAsync(path)).Refusal);
            }

            foreach (var (step, body) in new (string, object)[]
            {
                ("hold", new { version = 1, reason = "Access" }),
                ("continue", new { version = 1 }),
                ("reassign", new { version = 1, assigneeId = colleague.Member, reason = "Closer." }),
            })
            {
                Assert.Equal(NotFound, (await person.PostAsync($"service-calls/{call}/{step}", body)).Refusal);
            }

            Assert.Equal(
                HttpStatusCode.NotFound, (await TryPlanAsync(call, colleague.Member, person: person, version: 1)).Status);
            Assert.Equal(
                HttpStatusCode.NotFound, (await TryArriveAsync(person, planned)).Status);
            foreach (var day in new[] { on, Tomorrow })
            {
                var seen = await ReadDayAsync(day, person: person);
                Assert.Empty(seen.GetProperty("visits").EnumerateArray());
                AssertSilent(seen.GetRawText(), call);
                Assert.All(seen.GetProperty("people").EnumerateArray(), row =>
                {
                    Assert.True(IsEmpty(row, "lastPosition"));
                    Assert.True(IsEmpty(row, "workingOn"));
                });
            }
        }

        AssertSilent(await ExportAsync(Outside), call);
        Assert.Contains(Secret, await ExportAsync("handler"), StringComparison.Ordinal);
        Assert.Equal([call, open], await ListedAsync(handler.Client));
        var known = await ReadDayAsync(on, person: handler.Client);
        Assert.Equal(planned.Id, IdOf(Assert.Single(known.GetProperty("visits").EnumerateArray())));
    }

    [Fact]
    public async Task OnlyTheTeamTakesProposesAndGetsTheCall()
    {
        var refused = await TryCallAsync(SecretCall, planner.Client);
        Assert.NotEqual(HttpStatusCode.Created, refused.Status);
        Assert.Equal(0, await CountAsync("org.service_calls", "true"));
        Assert.Equal(
            WrongTarget, (await TryCallAsync(SecretCall with { Assignee = colleague.Member }, handler.Client)).Refusal);

        var call = await TakeCallAsync(SecretCall, handler.Client);

        var found = (await handler.Client.ReadAsync($"work-orders/{call}/visit-candidates")).EnumerateArray();
        Assert.Equal([Member], found.Select(row => row.GetProperty("membershipId").GetGuid()));
        Assert.Equal(
            (HttpStatusCode.Conflict, "schedule.no_permission"),
            (await TryPlanAsync(call, colleague.Member, person: handler.Client, version: 1)).Refusal);
        Assert.Equal(WrongTarget, (await handler.Client.PostAsync($"service-calls/{call}/reassign", new
        {
            version = 1,
            assigneeId = colleague.Member,
            reason = "Closer.",
        })).Refusal);
        Assert.Equal(0, await CountAsync("org.visits", "true"));
    }

    /// <summary>The visit ends with the assignment, and the former person keeps only that they had one.</summary>
    [Fact]
    public async Task WhoLeavesTheTeamLosesTheVisitAndItsWork()
    {
        var call = await TakeCallAsync(SecretCall, handler.Client);
        var visit = await TryPlanAsync(call, person: handler.Client, version: 1);
        Assert.Equal(HttpStatusCode.Created, visit.Status);

        await SetTeamAsync(team, handler.Member);

        Assert.Equal(Refused("visit.is_cancelled"), (await TryArriveAsync(Technician, visit)).Refusal);
        var own = await Technician.ReadAsync($"visits/{visit.Id}");
        Assert.True(IsEmpty(own, "work"));
        AssertSilent(own.GetRawText(), call);
    }

    /// <summary>A visit that has begun ends with the access to the work, and the person cannot read why.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARunningVisitEndsWhenItsPersonLosesTheWork(bool leavesTeam)
    {
        var other = await AddCategoryAsync("Doors");
        var call = await TakeCallAsync(SecretCall with { Category = leavesTeam ? Category : other }, handler.Client);
        var planned = await TryPlanAsync(call, person: handler.Client, version: 1);
        Assert.Equal(HttpStatusCode.Created, planned.Status);
        var visit = await ArriveAsync(planned);

        if (leavesTeam)
        {
            await SetTeamAsync(team, handler.Member);
        }
        else
        {
            Assert.Equal(
                HttpStatusCode.OK, (await MakeSensitiveAsync(other, await CreateTeamAsync(handler.Member))).Status);
        }

        var known = await handler.Client.ReadAsync($"visits/{visit.Id}");
        Assert.Equal(("Closed", "AccessLost"), (TextOf(known, "state"), TextOf(known, "closing")));
        Assert.True(IsEmpty(known, "finishedAt") && IsEmpty(known, "minutes") && IsEmpty(known, "closeReason"));
        Assert.Equal(1, await CountAsync("org.bookings", "released_at IS NOT NULL"));
        var own = await Technician.ReadAsync($"visits/{visit.Id}");
        Assert.True(IsEmpty(own, "work"));
        AssertSilent(own.GetRawText(), call);
        Assert.Equal(Refused("visit.is_closed"), (await TryFinishAsync(Technician, visit with { Body = own })).Refusal);
        Assert.Equal(NotFound, (await TryCloseAsync(planner.Client, visit)).Refusal);
    }

    /// <summary>The words of a planner may tell what the work is about, so they go away with the access to it.</summary>
    [Fact]
    public async Task WhoLosesTheWorkReadsOnlyTheOwnNoteOfAVisit()
    {
        var category = await AddCategoryAsync("Doors");
        var call = await TakeCallAsync(SecretCall with { Category = category });
        var closed = await TryCloseAsync(Planner, await ArriveAsync(await PlanVisitAsync(call)), Secret);
        Assert.Equal(HttpStatusCode.OK, closed.Status);
        var noted = await FinishAsync(await ArriveAsync(await PlanVisitAsync(call)), note: "Hinge is loose.");
        var before = await Technician.ReadAsync($"visits/{closed.Id}");
        Assert.Equal(Secret, TextOf(before, "closeReason"));
        Assert.False(IsEmpty(before, "closedByName"));

        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync(handler.Member))).Status);

        var own = await Technician.ReadAsync($"visits/{closed.Id}");
        Assert.Equal(("Closed", "ByPlanner"), (TextOf(own, "state"), TextOf(own, "closing")));
        Assert.True(IsEmpty(own, "work") && IsEmpty(own, "closeReason") && IsEmpty(own, "closedByName"));
        AssertSilent(own.GetRawText(), call);
        Assert.Equal("Hinge is loose.", TextOf(await Technician.ReadAsync($"visits/{noted.Id}"), "note"));
        Assert.Equal(Secret, TextOf(await handler.Client.ReadAsync($"visits/{closed.Id}"), "closeReason"));
    }

    private static void AssertSilent(string text, Guid call)
    {
        Assert.DoesNotContain(Secret, text, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretCaller, text, StringComparison.Ordinal);
        Assert.DoesNotContain(call.ToString(), text, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> ExportAsync(string person)
    {
        using var browser = await Api.SignInAsync(Organization, EmailOf(person));
        using var response = await browser.GetAsync(
            $"/api/v1/orgs/{Organization.Id}/service-calls/export?format=Csv&language=en");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(Token));
    }
}
