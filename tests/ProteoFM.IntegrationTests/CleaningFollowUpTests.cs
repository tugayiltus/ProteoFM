using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What is wrong at a place becomes one work, however often it is reported.</summary>
public sealed class CleaningFollowUpTests(DatabaseFixture database, StorageFixture storage)
    : CleaningTestBase(database, storage), IClassFixture<StorageFixture>
{
    private static Guid? WorkOf(JsonElement round, int index = 0)
    {
        var id = StopsOf(round)[index].GetProperty("followUpWorkOrderId");
        return id.ValueKind == JsonValueKind.Null ? null : id.GetGuid();
    }

    private Task<object?> CountAsync(string table) =>
        Organization.ExecuteAsync($"SELECT count(*) FROM org.{table} WHERE tenant_id = $1", Organization.Id);

    /// <summary>Another way for work to end than through the steps of a person, which other tests cover.</summary>
    private Task<object?> EndAsync(Guid work) => Organization.ExecuteAsync(
        "UPDATE org.work_orders SET status = 'Closed', closed_at = created_at WHERE id = $1", work);

    [Fact]
    public async Task ANonconformityThatIsReportedAgainMakesOneFollowUp()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var first = await StartCleaningAsync(program);
        await CleanAsync(first, 0, isClean: false);
        var work = WorkOf(await CleaningAsync(first));
        Assert.NotNull(work);

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = await StartCleaningAsync(program);
        await CleanAsync(second, 0, isClean: false);

        Assert.Equal(work, WorkOf(await CleaningAsync(second)));
        Assert.Equal(1L, await CountAsync("work_orders"));
        Assert.Equal(2L, await CountAsync("findings"));
        Assert.Equal(2, await Organization.ExecuteAsync(
            "SELECT reports FROM org.cleaning_follow_ups WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task TwoReportsAtTheSameMomentMakeOneFollowUp()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var first = await StartCleaningAsync(program);
        var second = await StartCleaningAsync(program);
        var inspections = new[] { await PrepareAsync(first, 0, isClean: false), await PrepareAsync(second, 0, isClean: false) };

        await Task.WhenAll(inspections.Select(SubmitAsync));

        Assert.Equal(1L, await CountAsync("work_orders"));
        Assert.Equal(1L, await CountAsync("cleaning_follow_ups"));
        var work = WorkOf(await CleaningAsync(first));
        Assert.NotNull(work);
        Assert.Equal(work, WorkOf(await CleaningAsync(second)));
    }

    [Fact]
    public async Task TwoFailedQuestionsOfOneVisitMakeOneFollowUp()
    {
        var procedure = await PublishedWithAsync(
            new { type = "yesNo", id = Seal, phase = "Work", label = "Is it clean?", isRequired = true },
            new { type = "yesNo", id = Noise, phase = "Work", label = "Is there soap?", isRequired = true, isCritical = true },
            PhotoField(Before, "Start"), PhotoField(After, "HandOver"));
        var program = await TryAddCleaningAsync(Daily(Stop(procedure, Places[0])), Terms());
        var round = await StartCleaningAsync(program.Id);
        var inspection = await PrepareAsync(round, 0, isClean: false);
        await AnswerAsync(Walker, inspection, Noise, 0, YesNo(Noise, false));
        await SubmitAsync(inspection);

        Assert.Equal(2L, await CountAsync("findings"));
        var work = WorkOf(await CleaningAsync(round));
        Assert.Equal(1L, await CountAsync("work_orders"));

        // The gravest question gives the work its name.
        Assert.Contains("Is there soap?", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "title"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterTheWorkEndedANewReportMakesNewWork()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var first = await StartCleaningAsync(program);
        await CleanAsync(first, 0, isClean: false);
        var work = WorkOf(await CleaningAsync(first))!.Value;
        await EndAsync(work);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = await StartCleaningAsync(program);
        var inspection = await PrepareAsync(second, 0, isClean: false);

        // As in life, time passes inside the request. The end of the old follow-up must not come after the hand-in.
        Api.Clock.Step = TimeSpan.FromMilliseconds(1);
        await SubmitAsync(inspection);
        Api.Clock.Step = TimeSpan.Zero;

        var next = WorkOf(await CleaningAsync(second));
        Assert.NotNull(next);
        Assert.NotEqual(work, next);

        // The first round still names the work of its own time.
        Assert.Equal(work, WorkOf(await CleaningAsync(first)));
        Assert.Equal(2L, await CountAsync("cleaning_follow_ups"));
    }

    [Fact]
    public async Task EachPlaceHasItsOwnFollowUpAndACleanPlaceHasNone()
    {
        var round = await StartedCleaningAsync();
        await CleanAsync(round, 0, isClean: false);
        await CleanAsync(round, 1, isClean: false);
        await CleanAsync(round, 2);

        var after = await CleaningAsync(round);
        Assert.NotNull(WorkOf(after, 0));
        Assert.NotNull(WorkOf(after, 1));
        Assert.NotEqual(WorkOf(after, 0), WorkOf(after, 1));
        Assert.Null(WorkOf(after, 2));
    }

    [Fact]
    public async Task AFollowUpOutsideTheLimitOfTheReaderIsHidden()
    {
        var limited = await SignInAsync("limited", Role.Planner);
        var round = await StartedCleaningAsync();
        await CleanAsync(round, 0, isClean: false);
        var address = $"{CleaningRounds}/{IdOf(round)}";
        Assert.NotNull(WorkOf(await limited.Client.ReadAsync(address)));

        await LimitToAsync(limited.Member, "calibration");

        Assert.Null(WorkOf(await limited.Client.ReadAsync(address)));
        Assert.NotNull(WorkOf(await CleaningAsync(round)));
    }

    /// <summary>Whether work follows is decided without the reader, and who reads the round sees only work of their own teams.</summary>
    [Fact]
    public async Task ASensitiveFollowUpStaysTheOnlyOneAndIsHidden()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var first = await StartCleaningAsync(program);
        var visit = await CleanAsync(first, 0, isClean: false);
        var work = WorkOf(await CleaningAsync(first))!.Value;
        var number = TextOf(
            Assert.Single(ItemsOf(await Planner.ReadAsync($"findings?inspectionId={visit}"))).GetProperty("correctiveWork"),
            "number")!;
        var category = await HideAsync(work);
        var second = await StartCleaningAsync(program);
        await CleanAsync(second, 0, isClean: false);

        Assert.Equal(1L, await CountAsync("work_orders"));
        foreach (var round in new[] { first, second })
        {
            var outside = await CleaningAsync(round);
            Assert.Null(WorkOf(outside));
            Assert.DoesNotContain(number, outside.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain(work.ToString(), outside.GetRawText(), StringComparison.Ordinal);
            Assert.Equal(work, WorkOf(await Walker.ReadAsync($"{CleaningRounds}/{IdOf(round)}")));
        }

        // The work that comes after it is about the same matter, so it is hidden too.
        await EndAsync(work);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var third = await StartCleaningAsync(program);
        await CleanAsync(third, 0, isClean: false);

        Assert.Null(WorkOf(await CleaningAsync(third)));
        var next = WorkOf(await Walker.ReadAsync($"{CleaningRounds}/{IdOf(third)}"));
        Assert.NotNull(next);
        Assert.NotEqual(work, next);
        Assert.Equal(category, await Organization.ExecuteAsync(
            "SELECT category_id FROM org.work_orders WHERE id = $1", next.Value));
    }

    /// <summary>While no type of work was in use, a report closed the ended follow-up and nothing came after it.</summary>
    [Fact]
    public async Task WorkAfterAClosedFollowUpStaysHidden()
    {
        var (program, category, _) = await ReportWithoutWorkAsync();

        var round = await StartCleaningAsync(program);
        await CleanAsync(round, 0, isClean: false);

        Assert.Null(WorkOf(await CleaningAsync(round)));
        await AssertHiddenAsync(WorkOf(await Walker.ReadAsync($"{CleaningRounds}/{IdOf(round)}"))!.Value, category);
    }

    [Fact]
    public async Task WorkThatAPlannerMakesAfterAHiddenFollowUpStaysHidden()
    {
        var (_, category, _, later) = await EndedHiddenWorkAsync();

        await AssertHiddenAsync(await OrderAsync(later), category);
    }

    /// <summary>The finding was reported while the matter went on. What closes after that does not change what it is about.</summary>
    [Fact]
    public async Task WorkThatAPlannerMakesStaysHiddenAfterTheEarlierFindingsClosed()
    {
        var (_, category, waiting) = await ReportWithoutWorkAsync();

        await AssertHiddenAsync(await OrderAsync(waiting), category);
    }

    /// <summary>The first report found no type of work. The work of the second one is about the same matter.</summary>
    [Fact]
    public async Task WorkForAFindingFromBeforeTheFirstWorkStaysHidden()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        await UseWorkTypesAsync(false);
        var first = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        Assert.Equal(0L, await CountAsync("work_orders"));
        await UseWorkTypesAsync(true);
        var round = await StartCleaningAsync(program);
        await CleanAsync(round, 0, isClean: false);
        var work = WorkOf(await CleaningAsync(round))!.Value;
        var category = await HideAsync(work);
        await EndAsync(work);

        await AssertHiddenAsync(await OrderAsync(first), category);
    }

    /// <summary>The same when a planner makes the first work of the matter by hand.</summary>
    [Fact]
    public async Task TheFirstWorkByHandCountsForTheOtherOpenFindings()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        await UseWorkTypesAsync(false);
        var closed = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        await CloseByHandAsync(closed);
        var first = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        var second = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        await UseWorkTypesAsync(true);

        var work = await OrderAsync(first);

        Assert.Equal(work, await OriginOfAsync(second));
        Assert.Equal(DBNull.Value, await OriginOfAsync(first));
        Assert.Equal(DBNull.Value, await OriginOfAsync(closed));
        var category = await HideAsync(work);
        await AssertHiddenAsync(await OrderAsync(second), category);
    }

    /// <summary>The finding was closed while the first work was made, so it has no origin when it is opened again.</summary>
    [Fact]
    public async Task WorkForAFindingThatIsOpenedAgainStaysHidden()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        await UseWorkTypesAsync(false);
        var again = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        var first = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        await CloseByHandAsync(again);
        await UseWorkTypesAsync(true);
        var work = await OrderAsync(first);
        var category = await HideAsync(work);
        await EndAsync(work);
        await StepAsync(Planner, again, "reopen", version => new { version, reason = "It is dirty again." });
        Assert.Equal(DBNull.Value, await OriginOfAsync(again));

        await AssertHiddenAsync(await OrderAsync(again), category);

        Assert.Equal(work, await OriginOfAsync(again));
    }

    /// <summary>The finding names no work itself. The worker finds the first work of the matter with its own rights.</summary>
    [Fact]
    public async Task TheWorkerSeesThatTheMatterOfAFindingBecameSensitive()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        await UseWorkTypesAsync(false);
        var again = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        var first = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        await CloseByHandAsync(again);
        await UseWorkTypesAsync(true);
        var work = await OrderAsync(first);
        await StepAsync(Planner, again, "reopen", version => new { version, reason = "It is dirty again." });
        Assert.Equal(DBNull.Value, await OriginOfAsync(again));
        var open = (await Admin.PostAsync("request-categories", new { name = "Cleaning", priority = "High" })).Id;
        Assert.True(await MayLeaveAsync(open, again));

        await HideAsync(work);

        Assert.False(await MayLeaveAsync(open, again));
    }

    [Fact]
    public async Task WorkForAnOldFindingTakesTheCategoryOfItsOwnMatter()
    {
        var (program, category, _, later) = await EndedHiddenWorkAsync();
        var round = await StartCleaningAsync(program);
        await CleanAsync(round, 0, isClean: false);
        var newer = WorkOf(await Walker.ReadAsync($"{CleaningRounds}/{IdOf(round)}"))!.Value;
        await Organization.ExecuteAsync("UPDATE org.work_orders SET category_id = NULL WHERE id = $1", newer);
        await EndAsync(newer);

        await AssertHiddenAsync(await OrderAsync(later), category);
    }

    /// <summary>Every finding of the hidden matter was verified. What is reported after that is another matter.</summary>
    [Fact]
    public async Task ANewMatterTakesNoCategoryFromAFinishedOne()
    {
        var (program, _, first, later) = await EndedHiddenWorkAsync();
        await CloseByHandAsync(first);
        await CloseByHandAsync(later);

        var round = await StartCleaningAsync(program);
        await CleanAsync(round, 0, isClean: false);

        var work = WorkOf(await CleaningAsync(round));
        Assert.NotNull(work);
        Assert.Equal(DBNull.Value, await Organization.ExecuteAsync(
            "SELECT category_id FROM org.work_orders WHERE id = $1", work.Value));
    }

    /// <summary>One work belongs to one finding, so a later finding of the place is corrected and verified by hand.</summary>
    [Fact]
    public async Task ALaterFindingIsClosedByHandWhileTheWorkGoesOn()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var origin = await CleanAsync(await StartCleaningAsync(program), 0, isClean: false);
        var second = await CleanAsync(await StartCleaningAsync(program), 0, isClean: false);
        Assert.False((await ReadFindingAsync(await FindingOfAsync(origin))).GetProperty("isFollowedElsewhere").GetBoolean());
        var id = await FindingOfAsync(second);

        var before = await ReadFindingAsync(id);
        Assert.True(before.GetProperty("isFollowedElsewhere").GetBoolean());
        Assert.False(before.GetProperty("canCreateOrder").GetBoolean());
        await CloseByHandAsync(id);

        var closed = await ReadFindingAsync(id);
        Assert.Equal("Closed", TextOf(closed.GetProperty("item"), "state"));
        Assert.False(closed.GetProperty("isFollowedElsewhere").GetBoolean());
        Assert.Equal(1L, await CountAsync("work_orders"));
    }

    /// <summary>The finding of the second report has no work of its own, and a planner cannot give it one beside the first.</summary>
    [Fact]
    public async Task APlannerCannotAddASecondWork()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        await CleanAsync(await StartCleaningAsync(program), 0, isClean: false);
        var second = await CleanAsync(await StartCleaningAsync(program), 0, isClean: false);
        var finding = IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync($"findings?inspectionId={second}"))));

        var refused = await Planner.PostAsync($"findings/{finding}/create-order", new { });

        Assert.Equal((HttpStatusCode.Conflict, "cleaning.work_exists"), refused.Refusal);
        Assert.Equal(1L, await CountAsync("work_orders"));
    }

    private async Task<bool> MayLeaveAsync(Guid category, Guid finding)
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing()
            .BuildServiceProvider(validateScopes: true);
        await using var scope = worker.CreateAsyncScope();
        var origins = scope.ServiceProvider.GetRequiredService<SuggestionOrigins>();
        return await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(Organization.Id, null),
            token => origins.IsOpenAsync(category, workTypeId: null, finding, alarmId: null, token), Token);
    }

    private async Task<Guid> FindingOfAsync(Guid inspection) =>
        IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync($"findings?inspectionId={inspection}"))));

    private Task<JsonElement> ReadFindingAsync(Guid id) => Planner.ReadAsync($"findings/{id}");

    private async Task StepAsync(OrganizationClient person, Guid id, string step, Func<int, object> createBody)
    {
        var version = (await ReadFindingAsync(id)).GetProperty("version").GetInt32();
        var answer = await person.PostAsync($"findings/{id}/{step}", createBody(version));
        Assert.True(answer.Status == HttpStatusCode.OK, $"{step}: {answer.Status} {answer.Body}");
    }

    private async Task CloseByHandAsync(Guid id)
    {
        await StepAsync(Planner, id, "assign", version => new
        {
            version,
            severity = "Critical",
            responsibleId = Technician.Member,
            dueAt = Api.Clock.GetUtcNow().AddDays(3),
        });
        await StepAsync(Walker, id, "correct", version => new
        {
            version,
            rootCause = "Nobody wiped it.",
            correction = "Wiped.",
            prevention = "Wipe it each day.",
        });
        await StepAsync(Planner, id, "verify", version => new { version, passed = true, reason = "Looked at it." });
    }

    /// <summary>Two findings of one place. The work of the first was moved to a sensitive category and has ended.</summary>
    private async Task<(Guid Program, Guid Category, Guid First, Guid Later)> EndedHiddenWorkAsync()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var round = await StartCleaningAsync(program);
        var first = await FindingOfAsync(await CleanAsync(round, 0, isClean: false));
        var work = WorkOf(await CleaningAsync(round))!.Value;
        var later = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        var category = await HideAsync(work);
        await EndAsync(work);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        return (program, category, first, later);
    }

    /// <summary>
    /// One more report of the hidden matter while no type of work was in use, so its finding has no work. After that the earlier
    /// findings were closed.
    /// </summary>
    private async Task<(Guid Program, Guid Category, Guid Waiting)> ReportWithoutWorkAsync()
    {
        var (program, category, first, later) = await EndedHiddenWorkAsync();
        await UseWorkTypesAsync(false);
        var waiting = await FindingOfAsync(await CleanAsync(await StartCleaningAsync(program), 0, isClean: false));
        Assert.Equal(1L, await CountAsync("work_orders"));
        await UseWorkTypesAsync(true);
        await CloseByHandAsync(first);
        await CloseByHandAsync(later);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        return (program, category, waiting);
    }

    private Task<object?> OriginOfAsync(Guid finding) => Organization.ExecuteAsync(
        "SELECT origin_work_order_id FROM org.findings WHERE id = $1", finding);

    /// <summary>Makes the work of a finding by hand.</summary>
    /// <returns>The work.</returns>
    private async Task<Guid> OrderAsync(Guid finding)
    {
        var made = await Admin.PostAsync($"findings/{finding}/create-order", new { });
        Assert.True(made.Status == HttpStatusCode.OK, $"order: {made.Status} {made.Body}");
        return (Guid)(await Organization.ExecuteAsync(
            "SELECT corrective_work_order_id FROM org.findings WHERE id = $1", finding))!;
    }

    /// <summary>Neither the planner nor the administrator is in the team of the category.</summary>
    private async Task AssertHiddenAsync(Guid work, Guid category)
    {
        Assert.Equal(category, await Organization.ExecuteAsync("SELECT category_id FROM org.work_orders WHERE id = $1", work));
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.GetAsync($"work-orders/{work}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await Walker.GetAsync($"work-orders/{work}")).Status);
    }

    private Task<object?> UseWorkTypesAsync(bool isActive) => Organization.ExecuteAsync(
        "UPDATE org.work_types SET is_active = $2 WHERE tenant_id = $1", Organization.Id, isActive);

    /// <summary>Gives the work to the team of the technician and to a category that only this team handles from now on.</summary>
    /// <returns>The category.</returns>
    private async Task<Guid> HideAsync(Guid work)
    {
        var category = (await Admin.PostAsync("request-categories", new { name = "Private", priority = "High" })).Id;
        var changed = await Admin.PutAsync($"work-orders/{work}", new
        {
            version = (await Admin.ReadAsync($"work-orders/{work}")).GetProperty("version").GetInt32(),
            locationId = Places[0],
            categoryId = category,
            workTypeId = WorkType,
            priority = "Medium",
            title = "The place",
            description = "Something is wrong there.",
        });
        Assert.True(changed.Status == HttpStatusCode.OK, $"work: {changed.Status} {changed.Body}");
        var team = await CreateTeamAsync(Technician.Member);
        await AssignAsync(work, assignee: null, team);
        var hidden = await MakeSensitiveAsync(category, team);
        Assert.True(hidden.Status == HttpStatusCode.OK, $"category: {hidden.Status} {hidden.Body}");
        return category;
    }
}
