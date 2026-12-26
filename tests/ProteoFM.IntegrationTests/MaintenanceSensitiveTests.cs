using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Everybody with the maintenance rights reads a plan and its calendar, so nothing sensitive may be in them.</summary>
[Collection(nameof(RunsAlone))]
public sealed class MaintenanceSensitiveTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private static readonly (HttpStatusCode, string) HasPlan =
        (HttpStatusCode.Conflict, "request_category.has_maintenance_plan");

    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    [Fact]
    public async Task APlanNeverNamesASensitiveCategory()
    {
        var category = await AddCategoryAsync("Private");
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync(Member))).Status);
        var terms = Daily() with { CategoryId = category };

        var created = await Planner.PostAsync("maintenance-plans", new { assetId = Pump, terms });
        Assert.Equal(WrongTarget, created.Refusal);
        Assert.Equal(WrongTarget, (await ChangeAsync(await DraftAsync(Daily()), terms)).Refusal);
    }

    [Fact]
    public async Task ACategoryOfAnyRevisionOfAPlanStaysOpen()
    {
        var team = await CreateTeamAsync(Member);
        var drafted = await AddCategoryAsync("Drafted");
        var plan = await PlanAsync(Daily());
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(plan, Daily() with { CategoryId = drafted })).Status);

        Assert.Equal(HasPlan, (await MakeSensitiveAsync(Category, team)).Refusal);
        Assert.Equal(HasPlan, (await MakeSensitiveAsync(drafted, team)).Refusal);

        await StepAsync(plan, "publish");
        await StepAsync(plan, "suspend", "The pump is lent out.");
        Assert.Equal(HasPlan, (await MakeSensitiveAsync(drafted, team)).Refusal);

        // The first revision is still in the history of the plan.
        Assert.Equal(HasPlan, (await MakeSensitiveAsync(Category, team)).Refusal);
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(await AddCategoryAsync("Never planned"), team)).Status);
    }

    [Fact]
    public async Task APlanAndASensitiveCategoryCannotPassEachOther()
    {
        var team = await CreateTeamAsync(Member);
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await using var hold = new NpgsqlCommand("SELECT 1 FROM platform.tenants WHERE id = $1 FOR NO KEY UPDATE", blocker);
        hold.Parameters.AddWithValue(Organization.Id);
        await hold.ExecuteNonQueryAsync(Token);
        var planning = Planner.PostAsync("maintenance-plans", new { assetId = Pump, terms = Daily() });
        await WaitForAsync(blocker);
        var closing = MakeSensitiveAsync(Category, team);
        await WaitForAsync(blocker, 2);
        await transaction.CommitAsync(Token);

        var (planned, closed) = (await planning, await closing);
        if (planned.Status == HttpStatusCode.Created)
        {
            Assert.Equal(HasPlan, closed.Refusal);
        }
        else
        {
            Assert.Equal(WrongTarget, planned.Refusal);
            Assert.Equal(HttpStatusCode.OK, closed.Status);
        }
    }

    [Fact]
    public async Task ASuspendedPlanOfASensitiveCategoryDoesNotGoOn()
    {
        var plan = await PlanAsync(Daily());
        await StepAsync(plan, "suspend", "The pump is lent out.");
        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = true WHERE id = $1", Category);

        Assert.Equal(WrongTarget, (await StepAsync(plan, "resume")).Refusal);

        await Organization.ExecuteAsync("UPDATE org.request_categories SET is_sensitive = false WHERE id = $1", Category);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "resume")).Status);
    }

    [Fact]
    public async Task WorkThatBecameSensitiveIsNotInTheCalendarOfOthers()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = await AddCategoryAsync("Private");
        Assert.Equal(
            HttpStatusCode.OK,
            (await MakeSensitiveAsync(category, await CreateTeamAsync(Member, handler.Member))).Status);
        var plan = await PlanAsync(Daily());
        var day = Today.AddDays(1);
        await GoToAsync(At(day));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        var other = new OrganizationClient(await Api.SignInAsync(Organization, handler.Email), Organization);
        var address = $"maintenance-plans/{plan}/occurrences/{Text(day)}";
        var calendar = $"maintenance-occurrences?from={Text(day)}&to={Text(day)}";
        Assert.Equal(work, Assert.Single(await OccurrencesAsync(day, day)).GetProperty("workOrderId").GetGuid());
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET category_id = $2, status = 'Closed', closed_at = created_at WHERE id = $1",
            work, category);

        // Whoever does not handle it learns neither the number nor that it is done.
        var hidden = Assert.Single(await OccurrencesAsync(day, day));
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("workOrderId").ValueKind);
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("workOrderNumber").ValueKind);
        Assert.NotEqual("Done", TextOf(hidden, "status"));
        Assert.DoesNotContain(
            $"{work}", (await Planner.ReadAsync(address)).GetRawText(), StringComparison.Ordinal);
        Assert.Equal(
            JsonValueKind.Null,
            (await Planner.ReadAsync($"assets/{Pump}/maintenance")).GetProperty("lastDoneAt").ValueKind);

        var seen = Assert.Single(ItemsOf(await other.ReadAsync(calendar)));
        Assert.Equal((work, "Done"), (seen.GetProperty("workOrderId").GetGuid(), TextOf(seen, "status")));
        Assert.NotEqual(
            JsonValueKind.Null,
            (await other.ReadAsync($"assets/{Pump}/maintenance")).GetProperty("lastDoneAt").ValueKind);
    }

    [Fact]
    public async Task AMoveOfSensitiveWorkIsNotShownToOthers()
    {
        var category = await AddCategoryAsync("Private");
        var handler = await SignInAsync("handler", Role.Planner);
        Assert.Equal(
            HttpStatusCode.OK,
            (await MakeSensitiveAsync(category, await CreateTeamAsync(Member, handler.Member))).Status);
        var plan = await PlanAsync(Daily());
        var day = Today.AddDays(1);
        await GoToAsync(At(day));
        await SweepAsync();
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(plan, day, day, Noon)).Status);
        var work = Assert.Single(await WorkOfAsync(plan));
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, category);
        var address = $"maintenance-plans/{plan}/occurrences/{Text(day)}";

        var hidden = await Planner.ReadAsync(address);
        Assert.Empty(hidden.GetProperty("moves").EnumerateArray());
        Assert.Equal(At(day), hidden.GetProperty("occurrence").GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal(
            At(day), Assert.Single(await OccurrencesAsync(day, day)).GetProperty("dueAt").GetDateTimeOffset());

        var other = new OrganizationClient(await Api.SignInAsync(Organization, handler.Email), Organization);
        var seen = await other.ReadAsync(address);
        Assert.Single(seen.GetProperty("moves").EnumerateArray());
        Assert.Equal(At(day, Noon), seen.GetProperty("occurrence").GetProperty("dueAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task SensitiveWorkKeepsItsTimeWithoutTheNameOfItsPlan()
    {
        var category = await AddCategoryAsync("Private");
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(category, await CreateTeamAsync(Member))).Status);
        var plan = await PlanAsync(Daily() with { StartsOn = Text(Today.AddDays(2)), WarningDays = 1 });
        await GoToAsync(At(Today.AddDays(1), Noon));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        await StepAsync(plan, "suspend", "The pump is lent out.");
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, category);
        var second = await DraftAsync(Daily());

        var found = Assert.Single((await Planner.ReadAsync($"maintenance-plans/{second}/conflicts")).EnumerateArray());
        Assert.Equal(JsonValueKind.Null, found.GetProperty("planId").ValueKind);
        Assert.Equal(JsonValueKind.Null, found.GetProperty("title").ValueKind);
        Assert.Equal(Conflict, (await StepAsync(second, "publish")).Refusal);
    }

    [Fact]
    public async Task TheConflictsOfAPlanDoNotTellWhenItsSensitiveWorkIsDue()
    {
        var category = await AddCategoryAsync("Private");
        var handler = await SignInAsync("handler", Role.Planner);
        Assert.Equal(
            HttpStatusCode.OK,
            (await MakeSensitiveAsync(category, await CreateTeamAsync(Member, handler.Member))).Status);
        var day = Today.AddDays(2);
        var plan = await PlanAsync(Daily() with { StartsOn = Text(day), WarningDays = 1 });
        await PlanAsync(Daily() with { StartsOn = Text(day), EndsOn = Text(day), LocalMinute = Noon });
        await GoToAsync(At(Today.AddDays(1), Noon));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        await StepAsync(plan, "suspend", "The pump is lent out.");
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET category_id = $2, due_at = $3 WHERE id = $1", work, category,
            At(day, Noon).ToUniversalTime());
        var address = $"maintenance-plans/{plan}/conflicts";

        var other = new OrganizationClient(await Api.SignInAsync(Organization, handler.Email), Organization);
        var seen = Assert.Single((await other.ReadAsync(address)).EnumerateArray());
        Assert.Equal(At(day, Noon), seen.GetProperty("dueAt").GetDateTimeOffset());

        Assert.Empty((await Planner.ReadAsync(address)).EnumerateArray());
        Assert.Equal(Conflict, (await StepAsync(plan, "resume")).Refusal);
    }

    [Fact]
    public async Task OnlyWhoHandlesSensitiveWorkMovesItsPeriod()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var category = await AddCategoryAsync("Private");
        Assert.Equal(
            HttpStatusCode.OK,
            (await MakeSensitiveAsync(category, await CreateTeamAsync(Member, handler.Member))).Status);
        var plan = await PlanAsync(Daily() with { EndsOn = Text(Today.AddDays(5)) });
        var day = Today.AddDays(1);
        await GoToAsync(At(day));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(plan));
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = $2 WHERE id = $1", work, category);

        Assert.Equal(NotFound, (await MoveAsync(plan, day, day, Noon)).Refusal);

        var other = new OrganizationClient(await Api.SignInAsync(Organization, handler.Email), Organization);
        var version = (await ReadPlanAsync(plan)).GetProperty("version").GetInt32();
        var moved = await other.PostAsync(
            $"maintenance-plans/{plan}/occurrences/{Text(day)}/reschedule",
            new { version, dueOn = Text(day), localMinute = Noon, reason = "The hall is closed." });
        Assert.Equal(HttpStatusCode.OK, moved.Status);
    }
}
