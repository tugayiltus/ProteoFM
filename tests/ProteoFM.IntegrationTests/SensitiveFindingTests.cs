using System.Net;
using System.Text.Json;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Nothing about work of a sensitive category comes out through its findings or through the work that is made from it, also
/// not to an administrator outside its teams. Runs alone, because the sweep takes the due rules of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class SensitiveFindingTests(DatabaseFixture database) : FindingTestBase(database)
{
    private const string Title = "The safe stands open.";

    private Person handler = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        handler = await SignInAsync("handler", Role.Planner);
    }

    [Fact]
    public async Task AFindingShowsOnlyToWhoeverMaySeeTheWork()
    {
        var id = await WriteAtWorkAsync(handler.Client, await SensitiveWorkAsync(handler), Title);

        foreach (var part in new[] { "", "/history" })
        {
            Assert.Equal(HttpStatusCode.OK, (await handler.Client.GetAsync($"{Findings}/{id}{part}")).Status);
            Assert.Equal(NotFound, (await Admin.GetAsync($"{Findings}/{id}{part}")).Refusal);
            Assert.Equal(NotFound, (await Planner.Client.GetAsync($"{Findings}/{id}{part}")).Refusal);
        }

        Assert.Equal(NotFound, (await TryAssignFindingAsync(Admin, id, Technician.Member)).Refusal);
        Assert.Equal(NotFound, (await TryCorrectAsync(Admin, id)).Refusal);
        Assert.Equal(NotFound, (await CreateOrderAsync(Admin, id)).Refusal);
        Assert.Equal(NotFound, (await TryVerifyAsync(Admin, id)).Refusal);
    }

    [Fact]
    public async Task AFailedItemOfItsFormIsHiddenToo()
    {
        var work = await SensitiveWorkAsync(handler, await TwoQuestionsAsync());
        var inspection = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await HandInAsync(inspection);

        Assert.Empty(await FindingsOfAsync(inspection));
        Assert.Single(ItemsOf(await handler.Client.ReadAsync($"{Findings}?inspectionId={inspection}")));
        Assert.Single(ItemsOf(await Technician.Client.ReadAsync($"{Findings}?inspectionId={inspection}")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?state=Open")]
    [InlineData("?state=Overdue")]
    [InlineData("?severity=Critical")]
    public async Task NoQueueNamesOrCountsIt(string filter)
    {
        var id = await WriteAtWorkAsync(handler.Client, await SensitiveWorkAsync(handler), Title);
        Done(await TryAssignFindingAsync(handler.Client, id, Technician.Member));
        await PassAsync(TimeSpan.FromDays(4));

        Assert.Equal(1, await CountAsync(handler.Client, filter));
        Assert.Equal(0, await CountAsync(Admin, filter));
        Assert.Equal(0, await CountAsync(Planner.Client, filter));
    }

    [Fact]
    public async Task WhoeverIsResponsibleSeesItWithoutTheWork()
    {
        var outsider = await SignInAsync("outsider", Role.Technician);
        var work = await SensitiveWorkAsync(handler);
        var id = await WriteAtWorkAsync(handler.Client, work, Title);
        Assert.Equal(NotFound, (await outsider.Client.GetAsync($"{Findings}/{id}")).Refusal);

        Done(await TryAssignFindingAsync(handler.Client, id, outsider.Member));

        var read = await outsider.Client.ReadAsync($"{Findings}/{id}");
        var origin = read.GetProperty("item").GetProperty("work");
        Assert.Equal(Title, TextOf(read.GetProperty("item"), "title"));
        Assert.Equal("InProgress", TextOf(origin, "status"));
        Assert.False(string.IsNullOrEmpty(TextOf(origin, "number")));
        Assert.Equal(JsonValueKind.Null, origin.GetProperty("details").ValueKind);
        Assert.DoesNotContain(work.ToString(), read.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(
            work,
            (await handler.Client.ReadAsync($"{Findings}/{id}")).GetProperty("item").GetProperty("work")
                .GetProperty("details").GetProperty("workOrderId").GetGuid());
        await CorrectAsync(outsider.Client, id);
    }

    [Fact]
    public async Task TheCorrectiveWorkStaysWithTheTeams()
    {
        var outsider = await SignInAsync("outsider", Role.Technician);
        var id = await WriteAtWorkAsync(handler.Client, await SensitiveWorkAsync(handler), Title);
        Done(await TryAssignFindingAsync(handler.Client, id, outsider.Member));

        var made = OrderOf(Done(await CreateOrderAsync(handler.Client, id)))!.Value;

        var own = await handler.Client.ReadAsync($"work-orders/{made}");
        Assert.Equal(Title, TextOf(own, "title"));
        Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{made}")).Refusal);
        Assert.Equal(NotFound, (await outsider.Client.GetAsync($"work-orders/{made}")).Refusal);
        Assert.DoesNotContain(Title, (await Admin.ReadAsync("work-orders")).GetRawText(), StringComparison.Ordinal);

        // The responsible person knows that there is such work, and nothing more about it.
        var seen = (await outsider.Client.ReadAsync($"{Findings}/{id}")).GetProperty("item").GetProperty("correctiveWork");
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("details").ValueKind);
        Assert.False(string.IsNullOrEmpty(TextOf(seen, "number")));
    }

    [Fact]
    public async Task WorkThatTheRuleMakesStaysWithTheTeams()
    {
        var saved = await Admin.PutAsync("finding-rule", new { version = 0, automaticWork = "EveryFailure" });
        Assert.True(saved.Status == HttpStatusCode.OK, $"rule: {saved.Status} {saved.Body}");
        var work = await SensitiveWorkAsync(handler, await TwoQuestionsAsync());
        await HandInAsync((await BeginAsync(Technician.Client, new { workOrderId = work })).Id);

        var finding = Assert.Single(ItemsOf(await handler.Client.ReadAsync(Findings)));

        var made = finding.GetProperty("correctiveWork").GetProperty("details").GetProperty("workOrderId").GetGuid();
        Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{made}")).Refusal);
        Assert.DoesNotContain(
            "Is the seal dry?", (await Admin.ReadAsync("work-orders")).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhoeverHasTheCorrectiveWorkKeepsTheFinding()
    {
        var mate = await SignInAsync("mate", Role.Technician);
        var category = await CategoryAsync();
        var work = await SaveWorkAsync(
            ("categoryId", category), ("assignment", new { assigneeId = Technician.Member }));
        var id = await WriteAtWorkAsync(Admin, work, Title);
        await AssignFindingAsync(id, mate.Member);
        var made = OrderOf(Done(await CreateOrderAsync(Admin, id)))!.Value;
        await AssignFindingAsync(id, Technician.Member);
        // Somebody has moved the corrective work out of the category, so the change does not take it from the mate.
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = NULL WHERE id = $1", made);

        await HideAsync(category, handler);

        Assert.Equal(HttpStatusCode.OK, (await mate.Client.GetAsync($"{Findings}/{id}")).Status);
        Assert.Equal(NotFound, (await Admin.GetAsync($"{Findings}/{id}")).Refusal);
    }

    [Fact]
    public async Task DependentWorkStaysWithTheTeams()
    {
        const string Cause = "The lock of the safe is broken.";
        var outsider = await SignInAsync("outsider", Role.Technician);
        var strangers = await CreateTeamAsync(outsider.Member);
        var main = await SensitiveWorkAsync(handler);
        var teams = ItemsOf(await handler.Client.ReadAsync($"work-orders/{main}/dependents/teams"));
        var team = Assert.Single(teams).GetProperty("id").GetGuid();

        Assert.NotEqual(strangers, team);
        Assert.Equal(
            WrongTarget, (await OpenDependentAsync(main, new { teamId = strangers, assigneeId = (Guid?)null }, Cause)).Refusal);
        var opened = await OpenDependentAsync(main, new { teamId = team, assigneeId = (Guid?)null }, Cause);

        Assert.True(opened.Status == HttpStatusCode.Created, $"dependent: {opened.Status} {opened.Body}");
        var made = Assert.Single(opened.Body.GetProperty("dependents").EnumerateArray()).GetProperty("details")
            .GetProperty("workOrderId").GetGuid();
        foreach (var part in new[] { "", "/dependents" })
        {
            Assert.Equal(HttpStatusCode.OK, (await handler.Client.GetAsync($"work-orders/{made}{part}")).Status);
            Assert.Equal(NotFound, (await Admin.GetAsync($"work-orders/{made}{part}")).Refusal);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WorkMadeEarlierIsHiddenWhenTheCategoryBecomesSensitive(bool isOutOfUse)
    {
        var category = await CategoryAsync();
        var origin = await SaveWorkAsync(
            ("categoryId", category), ("assignment", new { assigneeId = Technician.Member }));
        await SetRuleAsync(origin);
        await ActAsync(Technician.Client, origin, "start");
        if (isOutOfUse)
        {
            await Organization.ExecuteAsync("UPDATE org.request_categories SET is_active = false WHERE id = $1", category);
        }

        var repeated = await RepeatAsync(origin);
        var finding = await WriteAtWorkAsync(Admin, origin, Title);
        await AssignFindingAsync(finding, Technician.Member);
        var corrective = OrderOf(Done(await CreateOrderAsync(Admin, finding)))!.Value;
        var dependent = await MakeDependentAsync(origin);
        // What came from the repeated work was made while that had no category, on every level.
        var later = await WriteAtWorkAsync(Admin, repeated, Title);
        await AssignFindingAsync(later, Technician.Member);
        var ofRepeated = OrderOf(Done(await CreateOrderAsync(Admin, later)))!.Value;
        var dependentOfRepeated = await MakeDependentAsync(repeated);
        await SetRuleAsync(dependentOfRepeated);
        var repeatedDependent = await RepeatAsync(dependentOfRepeated);
        var deeper = await WriteAtWorkAsync(Admin, dependentOfRepeated, Title);
        await AssignFindingAsync(deeper, Technician.Member);
        var secondLevel = OrderOf(Done(await CreateOrderAsync(Admin, deeper)))!.Value;
        var linked = await CreateWorkAsync(Technician.Member);
        var tie = await LinkAsync(Admin, repeated, linked);
        Assert.True(tie.Status == HttpStatusCode.OK, $"link: {tie.Status} {tie.Body}");
        Guid[] work =
            [origin, corrective, dependent, repeated, ofRepeated, dependentOfRepeated, repeatedDependent, secondLevel];
        string[] all =
        [
            .. work.Select(id => $"work-orders/{id}"),
            .. new[] { finding, later, deeper }.Select(id => $"{Findings}/{id}"),
        ];
        foreach (var address in all)
        {
            Assert.Equal(HttpStatusCode.OK, (await Planner.Client.GetAsync(address)).Status);
        }

        await HideAsync(category, handler);

        foreach (var address in all)
        {
            Assert.Equal(NotFound, (await Planner.Client.GetAsync(address)).Refusal);
            Assert.Equal(NotFound, (await Admin.GetAsync(address)).Refusal);
            Assert.Equal(HttpStatusCode.OK, (await handler.Client.GetAsync(address)).Status);
        }

        // Work that was there before and was only linked belongs to somebody else.
        Assert.Equal(HttpStatusCode.OK, (await Planner.Client.GetAsync($"work-orders/{linked}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync($"work-orders/{linked}")).Status);
    }

    [Fact]
    public async Task ATieFromOtherWorkDoesNotShowIt()
    {
        var hidden = await SensitiveWorkAsync(handler);
        var other = await CreateWorkAsync(Technician.Member);
        // The technician can work on only one thing at a time.
        await ActAsync(Technician.Client, hidden, "hold", version => new { version, reason = "Parts" });
        await ActAsync(Technician.Client, other, "start");

        // An administrator who guesses its id cannot tie it to other work, and hears the same as for work that is not there.
        Assert.Equal(WrongTarget, (await LinkAsync(Admin, other, hidden)).Refusal);
        Assert.Equal(WrongTarget, (await LinkAsync(Admin, other, Guid.CreateVersion7())).Refusal);

        var linked = await LinkAsync(handler.Client, other, hidden);
        Assert.True(linked.Status == HttpStatusCode.OK, $"link: {linked.Status} {linked.Body}");
        var seen = Assert.Single(
            (await Admin.ReadAsync($"work-orders/{other}/dependents")).GetProperty("dependents").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("details").ValueKind);
    }

    private async Task SetRuleAsync(Guid source)
    {
        var rule = await Admin.PutAsync(
            $"work-orders/{source}/recurrence",
            new { version = 0, mode = "Calendar", unit = "Day", every = 1, localMinute = 360, endsOn = (DateOnly?)null });
        Assert.True(rule.Status == HttpStatusCode.OK, $"recurrence: {rule.Status} {rule.Body}");
    }

    /// <summary>The next work of the rule, as the worker makes it.</summary>
    private async Task<Guid> RepeatAsync(Guid source)
    {
        await PassAsync(TimeSpan.FromDays(2));
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        await worker.GetRequiredService<RecurrenceSweep>().RunAsync(Token);
        return (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_orders WHERE recurs_from_id = $1", source))!;
    }

    private static async Task<int> CountAsync(OrganizationClient person, string filter)
    {
        var page = await person.ReadAsync($"{Findings}{filter}");
        var total = page.GetProperty("total").GetInt32();
        Assert.Equal(ItemsOf(page).Count, total);
        return total;
    }

    private async Task<Answer> OpenDependentAsync(Guid main, object assignment, string diagnosis) =>
        await handler.Client.PostAsync($"work-orders/{main}/dependents", new
        {
            version = await WorkVersionAsync(main),
            title = "Change the lock",
            workTypeId = WorkType,
            priority = "High",
            assignment,
            diagnosis,
            reason = "Needs a locksmith.",
            isRequired = true,
        });

    private async Task<Guid> MakeDependentAsync(Guid main)
    {
        var opened = await OpenDependentAsync(
            main, new { teamId = (Guid?)null, assigneeId = Technician.Member }, "The lock of the safe is broken.");
        Assert.True(opened.Status == HttpStatusCode.Created, $"dependent: {opened.Status} {opened.Body}");
        return Assert.Single(opened.Body.GetProperty("dependents").EnumerateArray()).GetProperty("details")
            .GetProperty("workOrderId").GetGuid();
    }

    private async Task<Answer> LinkAsync(OrganizationClient person, Guid main, Guid other) => await person.PostAsync(
        $"work-orders/{main}/dependents/link",
        new
        {
            version = await WorkVersionAsync(main),
            workOrderId = other,
            diagnosis = "Worn.",
            reason = "Other team.",
            isRequired = true,
        });

    private async Task<int> WorkVersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", id))!;
}
