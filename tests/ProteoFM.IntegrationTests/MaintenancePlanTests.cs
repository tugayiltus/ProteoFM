using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class MaintenancePlanTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task APlanKeepsAllItsTerms()
    {
        var terms = Daily() with
        {
            Unit = "Month",
            Every = 3,
            EndsOn = Text(Today.AddYears(2)),
            TimeZone = "Europe/Istanbul",
            Months = [6, 7, 8],
            SkippedDays = [Text(Today.AddDays(40))],
            WarningDays = 14,
        };
        var id = await DraftAsync(terms);

        var plan = await ReadPlanAsync(id);
        Assert.Equal("Draft", TextOf(plan, "state"));
        Assert.Equal(JsonValueKind.Null, plan.GetProperty("current").ValueKind);
        Assert.Equal("P-1", TextOf(plan.GetProperty("asset"), "code"));
        var draft = plan.GetProperty("draft");
        Assert.Equal("Machines", TextOf(draft.GetProperty("category"), "name"));
        Assert.Equal(Member, draft.GetProperty("maintainer").GetProperty("assignee").GetProperty("id").GetGuid());
        var kept = draft.GetProperty("terms").Deserialize<Terms>(JsonSerializerOptions.Web)!;
        Assert.Equal(
            terms with { Months = [], SkippedDays = [] }, kept with { Months = [], SkippedDays = [] });
        Assert.Equal(terms.Months, kept.Months);
        Assert.Equal(terms.SkippedDays, kept.SkippedDays);
        Assert.Empty(await OccurrencesAsync(Today, Today.AddDays(300)));
    }

    [Fact]
    public async Task APublishedRevisionStaysAndAChangeMakesANewOne()
    {
        var id = await PlanAsync(Daily());
        Assert.Equal(WrongState, (await StepAsync(id, "publish")).Refusal);

        Assert.Equal(["reason"], (await ChangeAsync(id, Daily() with { LocalMinute = 420 }, reason: null)).Fields);
        var changed = await ChangeAsync(id, Daily() with { LocalMinute = 420 });
        Assert.Equal(Morning, MinuteOf(changed.Body, "current"));
        Assert.Equal(420, MinuteOf(changed.Body, "draft"));

        var published = await StepAsync(id, "publish");
        Assert.Equal(420, MinuteOf(published.Body, "current"));
        Assert.Equal(JsonValueKind.Null, published.Body.GetProperty("draft").ValueKind);
        var revisions = published.Body.GetProperty("revisions").EnumerateArray().ToList();
        Assert.Equal([2, 1], revisions.Select(row => row.GetProperty("number").GetInt32()));
        Assert.Equal("The season changed.", TextOf(revisions[0], "reason"));
        Assert.Equal(Morning, revisions[1].GetProperty("terms").GetProperty("localMinute").GetInt32());

        // Also the role of the server cannot change what is published.
        Assert.Equal(0L, await CountChangedAsync(id));
    }

    [Theory]
    [InlineData("title")]
    [InlineData("estimateMinutes")]
    [InlineData("assigneeId")]
    [InlineData("every")]
    [InlineData("warningDays")]
    [InlineData("localMinute")]
    [InlineData("startsOn")]
    [InlineData("endsOn")]
    [InlineData("timeZone")]
    [InlineData("months")]
    [InlineData("skippedDays")]
    public async Task AWrongTermIsRefused(string field)
    {
        var good = Daily();
        var wrong = field switch
        {
            "title" => good with { Title = " " },
            "estimateMinutes" => good with { EstimateMinutes = 0 },
            "assigneeId" => good with { AssigneeId = null },
            "every" => good with { Every = 0 },
            "warningDays" => good with { WarningDays = 2 },
            "localMinute" => good with { LocalMinute = 1440 },
            "startsOn" => good with { StartsOn = "1999-01-01" },
            "endsOn" => good with { EndsOn = Text(Today.AddDays(-1)) },
            "timeZone" => good with { TimeZone = "Mars/Base" },
            "months" => good with { Months = [13] },
            _ => good with { SkippedDays = [.. Enumerable.Range(1, 101).Select(day => Text(Today.AddDays(day)))] },
        };

        var answer = await Planner.PostAsync("maintenance-plans", new { assetId = Pump, terms = wrong });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), answer.Refusal);
        Assert.Equal([field], answer.Fields);
    }

    [Fact]
    public async Task APlanWithoutAPeriodToComeIsNotPublished()
    {
        var past = Daily() with { StartsOn = Text(Today.AddDays(-10)), EndsOn = Text(Today.AddDays(-5)) };

        var answer = await StepAsync(await DraftAsync(past), "publish");

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), answer.Refusal);
        Assert.Equal(["endsOn"], answer.Fields);
    }

    [Fact]
    public async Task AMovedPeriodFollowsTheNextRevisionAndStaysBeforeItsEnd()
    {
        var plan = await PlanAsync(Daily());
        var period = Today.AddDays(5);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(plan, period, Today.AddDays(8), Morning + 90)).Status);
        var terms = Daily() with { Title = "Change the oil", EndsOn = Text(Today.AddDays(7)) };
        await ChangeAsync(plan, terms);

        var refused = await StepAsync(plan, "publish");
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal("maintenance.moved_after_end", CodeOf(refused, "endsOn"));

        await ChangeAsync(plan, terms with { EndsOn = Text(Today.AddDays(8)) });
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "publish")).Status);
        var moved = (await OccurrencesAsync(period, Today.AddDays(8)))
            .Single(row => TextOf(row, "periodOn") == Text(period));
        Assert.Equal("Change the oil", TextOf(moved, "title"));
        Assert.Equal(At(Today.AddDays(8), Morning + 90), moved.GetProperty("dueAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task PlansAreFoundByTheirShownTitleAndByTheirAsset()
    {
        var other = await AddAssetAsync("BOILER-7");
        var published = await PlanAsync(Daily() with { Title = "Clean the filter" });
        await ChangeAsync(published, Daily() with { Title = "Replace the belt" });
        var draft = await DraftAsync(Daily() with { Title = "Check the valve" }, other);

        async Task<Guid[]> FindAsync(string text) =>
            [.. ItemsOf(await Planner.ReadAsync($"maintenance-plans?search={text}")).Select(row => row.GetProperty("id").GetGuid())];

        Assert.Equal([published], await FindAsync("FILTER"));
        Assert.Empty(await FindAsync("belt"));
        Assert.Equal([draft], await FindAsync("valve"));
        Assert.Equal([draft], await FindAsync("boiler-7"));
        Assert.Empty(await FindAsync("%25"));
    }

    /// <summary>28 daily plans have more than 10,000 periods in a year.</summary>
    [Fact]
    public async Task ARangeWithTooManyPeriodsIsRefusedAndNotCutShort()
    {
        var plan = await PlanAsync(Daily());
        await CopyPlanAsync(plan, 27, "UTC");
        var (from, to) = (Today.AddDays(1), Today.AddDays(366));
        var year = $"maintenance-occurrences?from={Text(from)}&to={Text(to)}";

        foreach (var address in (string[])[year, year.Replace("?", "/summary?", StringComparison.Ordinal)])
        {
            var refused = await Planner.GetAsync(address);
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
            Assert.Equal("maintenance.too_many_periods", CodeOf(refused, "to"));
        }

        Assert.Equal(100, (await OccurrencesAsync(from, to, $"&planId={plan}")).Count);
        Assert.Equal(28, (await OccurrencesAsync(to, to)).Count);
    }

    [Fact]
    public async Task ARepeatedRequestWithTheSameKeyMakesOnePlan()
    {
        var body = new { assetId = Pump, terms = Daily() };
        var key = Guid.NewGuid().ToString();

        var first = await Planner.PostAsync("maintenance-plans", body, key);
        await Planner.PostAsync("maintenance-plans", body, key);
        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal(1, (await Planner.ReadAsync("maintenance-plans")).GetProperty("total").GetInt32());

        var step = new { version = 1 };
        await Planner.PostAsync($"maintenance-plans/{first.Id}/publish", step, key + "-publish");
        await Planner.PostAsync($"maintenance-plans/{first.Id}/publish", step, key + "-publish");
        Assert.Equal(2, (await ReadPlanAsync(first.Id)).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task AnOldVersionIsRefused()
    {
        var id = await PlanAsync(Daily());

        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await Planner.PostAsync($"maintenance-plans/{id}/suspend", new { version = 1, reason = "Old." })).Refusal);
        Assert.Equal(["reason"], (await StepAsync(id, "suspend", " ")).Fields);
    }

    [Fact]
    public async Task TheSecondOfTwoConflictingPlansIsNotPublishedUntilItGetsAnotherDate()
    {
        var first = await PlanAsync(Daily());
        var terms = Daily() with { Title = "Check the belt", LocalMinute = Morning + 30 };
        var second = await DraftAsync(terms);

        Assert.Equal(Conflict, (await StepAsync(second, "publish")).Refusal);
        Assert.Equal("Draft", TextOf(await ReadPlanAsync(second), "state"));
        var found = (await Planner.ReadAsync($"maintenance-plans/{second}/conflicts")).EnumerateArray().First();
        Assert.Equal("Asset", TextOf(found, "kind"));
        Assert.Equal(first, found.GetProperty("planId").GetGuid());
        Assert.Equal(At(Today.AddDays(1)), found.GetProperty("otherDueAt").GetDateTimeOffset());

        var changed = terms with { LocalMinute = Morning + Estimate };
        Assert.Equal(["reason"], (await ChangeAsync(second, changed, reason: null)).Fields);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(second, changed, "The belt waits.")).Status);
        var published = await StepAsync(second, "publish");
        Assert.Equal(HttpStatusCode.OK, published.Status);
        Assert.Equal("The belt waits.", TextOf(published.Body.GetProperty("current"), "reason"));
    }

    [Theory]
    [InlineData("Assignee")]
    [InlineData("Team")]
    [InlineData(null)]
    public async Task APersonOrATeamIsNotPlannedTwiceAtTheSameTime(string? kind)
    {
        var team = await CreateTeamAsync(Member);
        var other = await CreateTeamAsync();
        var terms = kind == "Assignee" ? Daily() : Daily() with { AssigneeId = null, TeamId = team };
        await PlanAsync(terms);

        var second = await DraftAsync(kind is null ? terms with { TeamId = other } : terms, await AddAssetAsync("P-2"));
        var answer = await StepAsync(second, "publish");

        if (kind is null)
        {
            Assert.Equal(HttpStatusCode.OK, answer.Status);
            return;
        }

        Assert.Equal(Conflict, answer.Refusal);
        var found = (await Planner.ReadAsync($"maintenance-plans/{second}/conflicts")).EnumerateArray().First();
        Assert.Equal(kind, TextOf(found, "kind"));
    }

    [Fact]
    public async Task AMoveNeedsAFreeDateInTheFutureAndAPeriodOfThePlan()
    {
        var id = await PlanAsync(Daily() with { Every = 2, EndsOn = Text(Today.AddDays(9)) });
        var first = Today.AddDays(1);

        Assert.Equal(["dueOn"], (await MoveAsync(id, first, Today.AddDays(-1))).Fields);
        Assert.Equal(["dueOn"], (await MoveAsync(id, first, Today.AddDays(10))).Fields);
        Assert.Equal(["localMinute"], (await MoveAsync(id, first, first, 1440)).Fields);
        Assert.Equal(NotFound, (await MoveAsync(id, first.AddDays(1), first.AddDays(3))).Refusal);
        Assert.Equal(Conflict, (await MoveAsync(id, first, first.AddDays(2), Morning + 10)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(id, first, first.AddDays(1))).Status);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(id, first, first.AddDays(3))).Status);

        var details = await Planner.ReadAsync($"maintenance-plans/{id}/occurrences/{Text(first)}");
        Assert.Equal(
            [At(first), At(first.AddDays(1))],
            details.GetProperty("moves").EnumerateArray().Select(row => row.GetProperty("fromDueAt").GetDateTimeOffset()));
        Assert.Equal(At(first), details.GetProperty("occurrence").GetProperty("firstDueAt").GetDateTimeOffset());
        Assert.False(details.GetProperty("occurrence").GetProperty("isFirstDueBroken").GetBoolean());
    }

    [Theory]
    [InlineData("0001-01-01")]
    [InlineData("1899-12-31")]
    [InlineData("9999-12-31")]
    public async Task ADayThatIsNoPeriodIsNotFound(string day)
    {
        var id = await PlanAsync(Daily());

        Assert.Equal(NotFound, (await Planner.GetAsync($"maintenance-plans/{id}/occurrences/{day}")).Refusal);
    }

    /// <summary>The week, the month, the list, the numbers and the asset read the same periods.</summary>
    [Fact]
    public async Task EveryViewShowsTheSamePeriods()
    {
        var oil = await AddCategoryAsync("Oil");
        var other = await AddAssetAsync("P-2");
        await PlanAsync(Daily() with { Unit = "Week" });
        await PlanAsync(Daily() with { Unit = "Week", CategoryId = oil, LocalMinute = 600 }, other);
        var (from, to) = (Today, Today.AddDays(27));

        var month = Keys(await OccurrencesAsync(from, to));
        Assert.Equal(8, month.Count);
        var weeks = new List<string>();
        for (var week = 0; week < 4; week++)
        {
            weeks.AddRange(Keys(await OccurrencesAsync(from.AddDays(week * 7), from.AddDays((week * 7) + 6))));
        }

        Assert.Equal(month, weeks);
        List<string> ofAssets =
        [
            .. Keys(await OccurrencesAsync(from, to, $"&assetId={Pump}")),
            .. Keys(await OccurrencesAsync(from, to, $"&assetId={other}")),
        ];
        Assert.Equal(month.Order(), ofAssets.Order());
        var pages = new List<string>();
        for (var page = 1; page <= 3; page++)
        {
            pages.AddRange(Keys(ItemsOf(await Planner.ReadAsync(
                $"maintenance-occurrences?from={Text(from)}&to={Text(to)}&page={page}&pageSize=3"))));
        }

        Assert.Equal(month, pages);
        var counts = (await Planner.ReadAsync($"maintenance-occurrences/summary?from={Text(from)}&to={Text(to)}"))
            .EnumerateArray().ToList();
        Assert.Equal(["Machines", "Oil"], counts.Select(row => TextOf(row.GetProperty("category"), "name")));
        Assert.All(counts, row => Assert.Equal((4, "Coming"), (row.GetProperty("count").GetInt32(), TextOf(row, "status"))));
        Assert.Equal(4, (await OccurrencesAsync(from, to, $"&categoryId={oil}&status=Coming")).Count);
        Assert.Empty(await OccurrencesAsync(from, to, "&status=Late"));
    }

    [Theory]
    [InlineData(0, 366, "to")]
    [InlineData(1, 0, "to")]
    [InlineData(2000, 2001, "to")]
    public async Task ARangeOutsideOfTheLimitsIsRefused(int from, int to, string field) =>
        Assert.Equal(
            [field],
            (await Planner.GetAsync(
                $"maintenance-occurrences?from={Text(Today.AddDays(from))}&to={Text(Today.AddDays(to))}")).Fields);

    [Fact]
    public async Task ThePreviewShowsPlaceTimeAndMaintainerAndKeepsNothing()
    {
        var terms = Daily() with { TimeZone = "Europe/Berlin", WarningDays = 1 };

        var preview = (await Planner.PostAsync("maintenance-plans/preview", new { assetId = Pump, terms })).Body;

        Assert.Equal(Organization.FacilityId, preview.GetProperty("facility").GetProperty("id").GetGuid());
        Assert.Equal("Europe/Berlin", TextOf(preview, "timeZone"));
        Assert.Equal(Member, preview.GetProperty("maintainer").GetProperty("assignee").GetProperty("id").GetGuid());
        var periods = preview.GetProperty("periods").EnumerateArray().ToList();
        Assert.Equal(12, periods.Count);
        var start = periods[0].GetProperty("startsAt").GetDateTimeOffset();
        Assert.Equal(start.AddMinutes(Estimate), periods[0].GetProperty("endsAt").GetDateTimeOffset());
        Assert.Equal(start.AddDays(-1), periods[0].GetProperty("workAt").GetDateTimeOffset());
        Assert.Equal(0, (await Planner.ReadAsync("maintenance-plans")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task OnlyPeopleWhoPlanWorkSeeAndChangePlans()
    {
        var id = await PlanAsync(Daily());
        var requester = (await SignInAsync("guest", Role.Requester)).Client;
        foreach (var person in new[] { Technician, requester })
        {
            Assert.Equal(Forbidden, (await person.GetAsync("maintenance-plans")).Refusal);
            Assert.Equal(Forbidden, (await person.GetAsync($"maintenance-plans/{id}")).Refusal);
            Assert.Equal(Forbidden, (await person.GetAsync($"maintenance-plans/{id}/conflicts")).Refusal);
            Assert.Equal(
                Forbidden,
                (await person.GetAsync($"maintenance-occurrences?from={Text(Today)}&to={Text(Today)}")).Refusal);
            Assert.Equal(
                Forbidden, (await person.PostAsync("maintenance-plans", new { assetId = Pump, terms = Daily() })).Refusal);
            Assert.Equal(
                Forbidden,
                (await person.PostAsync("maintenance-plans/preview", new { assetId = Pump, terms = Daily() })).Refusal);
            foreach (var step in new[] { "publish", "suspend", "resume" })
            {
                Assert.Equal(
                    Forbidden,
                    (await person.PostAsync($"maintenance-plans/{id}/{step}", new { version = 2, reason = "No." })).Refusal);
            }

            Assert.Equal(
                Forbidden,
                (await person.PostAsync(
                    $"maintenance-plans/{id}/occurrences/{Text(Today.AddDays(1))}/reschedule",
                    new { version = 2, dueOn = Text(Today.AddDays(2)), localMinute = 0, reason = "No." })).Refusal);
        }

        Assert.Equal(Forbidden, (await requester.GetAsync($"assets/{Pump}/maintenance")).Refusal);
    }

    [Fact]
    public async Task APlannerOfOneSiteSeesOnlyItsPlans()
    {
        var site = await Admin.AddFacilityAsync("NORTH");
        var elsewhere = await AddAssetAsync("N-1", site);
        var here = await PlanAsync(Daily());
        var team = (await Admin.PostAsync("teams", new { facilityId = site, name = "North" })).Id;
        var mine = await PlanAsync(Daily() with { AssigneeId = null, TeamId = team }, elsewhere);
        var planner = await SignInAsync("north", Role.Planner);
        await Organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", planner.Member);
        await Organization.GrantAsync(planner.Member, site, Role.Planner);

        Assert.Equal(
            mine, Assert.Single(ItemsOf(await planner.Client.ReadAsync("maintenance-plans"))).GetProperty("id").GetGuid());
        Assert.Equal(NotFound, (await planner.Client.GetAsync($"maintenance-plans/{here}")).Refusal);
        Assert.Equal(
            NotFound, (await planner.Client.PostAsync($"maintenance-plans/{here}/suspend", new { version = 2, reason = "No." }))
                .Refusal);
        Assert.Equal(NotFound, (await planner.Client.GetAsync($"assets/{Pump}/maintenance")).Refusal);
        Assert.Equal(
            WrongTarget,
            (await planner.Client.PostAsync("maintenance-plans", new { assetId = Pump, terms = Daily() })).Refusal);
        var seen = ItemsOf(await planner.Client.ReadAsync(
            $"maintenance-occurrences?from={Text(Today)}&to={Text(Today.AddDays(5))}"));
        Assert.NotEmpty(seen);
        Assert.All(seen, row => Assert.Equal(mine, row.GetProperty("planId").GetGuid()));
    }

    [Fact]
    public async Task AnotherOrganizationNeitherSeesNorUsesThePlan()
    {
        var id = await PlanAsync(Daily());
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        Assert.Equal(0, (await stranger.ReadAsync("maintenance-plans")).GetProperty("total").GetInt32());
        Assert.Equal(NotFound, (await stranger.GetAsync($"maintenance-plans/{id}")).Refusal);
        Assert.Equal(NotFound, (await stranger.GetAsync($"maintenance-plans/{id}/occurrences/{Text(Today.AddDays(1))}")).Refusal);
        Assert.Equal(NotFound, (await stranger.PostAsync($"maintenance-plans/{id}/publish", new { version = 2 })).Refusal);
        Assert.Equal(NotFound, (await stranger.GetAsync($"assets/{Pump}/maintenance")).Refusal);
        Assert.Empty(ItemsOf(await stranger.ReadAsync(
            $"maintenance-occurrences?from={Text(Today)}&to={Text(Today.AddDays(5))}")));
        Assert.Equal(
            WrongTarget, (await stranger.PostAsync("maintenance-plans", new { assetId = Pump, terms = Daily() })).Refusal);
    }

    private static int MinuteOf(JsonElement plan, string revision) =>
        plan.GetProperty(revision).GetProperty("terms").GetProperty("localMinute").GetInt32();

    private static List<string> Keys(IReadOnlyList<JsonElement> rows) =>
        [.. rows.Select(row => $"{TextOf(row, "planId")} {TextOf(row, "periodOn")} {TextOf(row, "dueAt")}")];

    /// <summary>Tries to change published revisions with the role of the server, inside the organization.</summary>
    private async Task<long> CountChangedAsync(Guid plan)
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var enter = new Npgsql.NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true)", connection);
        enter.Parameters.AddWithValue(Organization.Id.ToString());
        await enter.ExecuteNonQueryAsync(Token);
        await using var change = new Npgsql.NpgsqlCommand(
            "UPDATE org.maintenance_plan_revisions SET title = 'Other' WHERE plan_id = $1", connection);
        change.Parameters.AddWithValue(plan);
        return await change.ExecuteNonQueryAsync(Token);
    }
}
