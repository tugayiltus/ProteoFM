using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A plan names a procedure, and the work of each period keeps the version that it was made with.</summary>
public sealed class MaintenanceProcedureTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private const string Code = "PUMP-1";
    private const string Title = "Check the pump";

    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    [Fact]
    public async Task TheWorkOfAPeriodTakesTheNewestVersionAndKeepsIt()
    {
        var procedure = await AddProcedureAsync(Code, versions: 1);
        var plan = await PlanAsync(Daily() with { ProcedureId = procedure });
        await AddVersionAsync(Organization, procedure, 2);
        var day = Today.AddDays(1);

        await GoToAsync(At(day));
        await SweepAsync();
        await SweepAsync();
        var first = Assert.Single(await WorkOfAsync(plan));
        Assert.Equal(2, await NumberAsync(first));

        await AddVersionAsync(Organization, procedure, 3);
        await GoToAsync(At(day.AddDays(1)));
        await SweepAsync();

        var work = await WorkOfAsync(plan);
        Assert.Equal(2, work.Count);
        Assert.Equal(2, await NumberAsync(work[0]));
        Assert.Equal(3, await NumberAsync(work[1]));
        // The technician reads the questions through the work, without the library.
        Assert.Equal(
            2, (await Technician.ReadAsync($"work-orders/{first}/procedure")).GetProperty("number").GetInt32());
    }

    /// <summary>The same as for repeated work: a plan must not lose its questions without a word.</summary>
    [Fact]
    public async Task APublishedPlanGoesOnWithTheNewestVersionOfAnArchivedProcedure()
    {
        var procedure = await AddProcedureAsync(Code, versions: 1);
        var plan = await PlanAsync(Daily() with { ProcedureId = procedure });
        await AddVersionAsync(Organization, procedure, 2);
        await ArchiveAsync(procedure);

        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        await SweepAsync();

        Assert.Equal(2, await NumberAsync(Assert.Single(await WorkOfAsync(plan))));
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("archived")]
    [InlineData("foreign")]
    [InlineData("unknown")]
    public async Task OnlyAPublishedProcedureOfTheOrganizationThatIsNotArchivedCanBeChosen(string kind)
    {
        var refused = Daily() with { ProcedureId = await UnusableAsync(kind) };

        AssertRefused(await Planner.PostAsync("maintenance-plans", new { assetId = Pump, terms = refused }));
        AssertRefused(await Planner.PostAsync("maintenance-plans/preview", new { assetId = Pump, terms = refused }));
        var draft = await DraftAsync(Daily());
        AssertRefused(await ChangeAsync(draft, refused));
        var published = await PlanAsync(Daily() with { LocalMinute = Noon });
        AssertRefused(await ChangeAsync(published, refused));

        Assert.Equal(JsonValueKind.Null, ProcedureIn(await ReadPlanAsync(draft), "draft").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await ReadPlanAsync(published)).GetProperty("draft").ValueKind);
    }

    [Fact]
    public async Task AProcedureThatWasArchivedAfterTheDraftStopsThePublicationUntilItIsTakenAway()
    {
        var procedure = await AddProcedureAsync(Code, versions: 1);
        var plan = await DraftAsync(Daily() with { ProcedureId = procedure });
        await ArchiveAsync(procedure);

        AssertRefused(await StepAsync(plan, "publish"));
        Assert.Equal("Draft", TextOf(await ReadPlanAsync(plan), "state"));

        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(plan, Daily())).Status);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "publish")).Status);
        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        var work = await Planner.ReadAsync($"work-orders/{Assert.Single(await WorkOfAsync(plan))}");
        Assert.Equal(JsonValueKind.Null, work.GetProperty("procedure").ValueKind);
    }

    /// <summary>A planner has to be able to move a date without losing the questions.</summary>
    [Fact]
    public async Task APublishedPlanKeepsItsProcedureThroughAChangeAfterItWasArchived()
    {
        var procedure = await AddProcedureAsync(Code, versions: 2);
        var plan = await PlanAsync(Daily() with { ProcedureId = procedure });
        await ArchiveAsync(procedure);
        var later = Daily() with { ProcedureId = procedure, LocalMinute = Noon };

        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(plan, later)).Status);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "publish")).Status);

        Assert.Equal(procedure, IdOf(ProcedureIn(await ReadPlanAsync(plan), "current")));
        await GoToAsync(At(Today.AddDays(1), Noon));
        await SweepAsync();
        Assert.Equal(2, await NumberAsync(Assert.Single(await WorkOfAsync(plan))));
    }

    [Fact]
    public async Task AnArchivedProcedureCannotComeBackAfterItWasReplaced()
    {
        var archived = await AddProcedureAsync(Code, versions: 1);
        var terms = Daily() with { ProcedureId = archived };
        var plan = await PlanAsync(terms);
        await ArchiveAsync(archived);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(plan, Daily())).Status);
        // The published revision still has it, so the draft may take it back.
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(plan, terms)).Status);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(plan, Daily())).Status);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "publish")).Status);

        AssertRefused(await ChangeAsync(plan, terms));

        var other = await PlanAsync(Daily() with { LocalMinute = Noon });
        AssertRefused(await ChangeAsync(other, terms));
    }

    /// <summary>A client from before the field must not take the procedure away without knowing it.</summary>
    [Fact]
    public async Task TermsThatDoNotNameTheFieldAreRefused()
    {
        var procedure = await AddProcedureAsync(Code, versions: 1);
        var plan = await PlanAsync(Daily() with { ProcedureId = procedure });
        var version = (await ReadPlanAsync(plan)).GetProperty("version").GetInt32();
        var old = JsonSerializer.SerializeToNode(Daily(), JsonSerializerOptions.Web)!.AsObject();
        Assert.True(old.Remove("procedureId"));

        var changed = await Planner.PutAsync($"maintenance-plans/{plan}", new { version, reason = "Later.", terms = old });
        var made = await Planner.PostAsync("maintenance-plans", new { assetId = Pump, terms = old });

        Assert.Equal((HttpStatusCode.BadRequest, "request.invalid"), changed.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "request.invalid"), made.Refusal);
        var kept = await ReadPlanAsync(plan);
        Assert.Equal(procedure, IdOf(ProcedureIn(kept, "current")));
        Assert.Equal(JsonValueKind.Null, kept.GetProperty("draft").ValueKind);
    }

    /// <summary>The procedure is being archived while a plan chooses it. The plan waits and then sees it.</summary>
    [Fact]
    public async Task AChoiceWaitsForAnArchiveThatIsNotFinished()
    {
        var procedure = await AddProcedureAsync(Code, versions: 1);
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await using var archive = new Npgsql.NpgsqlCommand(
            "UPDATE org.procedures SET is_active = false WHERE id = $1", blocker);
        archive.Parameters.AddWithValue(procedure);
        Assert.Equal(1, await archive.ExecuteNonQueryAsync(Token));

        var choice = Planner.PostAsync(
            "maintenance-plans", new { assetId = Pump, terms = Daily() with { ProcedureId = procedure } });
        await WaitForAsync(blocker);
        await transaction.CommitAsync(Token);

        AssertRefused(await choice);
    }

    [Fact]
    public async Task AnotherProcedureCountsOnlyAfterThePublicationAndThePublishedRevisionStays()
    {
        var first = await AddProcedureAsync(Code, versions: 1);
        var second = await AddProcedureAsync("PUMP-2", versions: 1);
        var plan = await PlanAsync(Daily() with { ProcedureId = first });

        var changed = await ChangeAsync(plan, Daily() with { ProcedureId = second });
        Assert.Equal(first, IdOf(ProcedureIn(changed.Body, "current")));
        Assert.Equal(second, IdOf(ProcedureIn(changed.Body, "draft")));
        var day = Today.AddDays(1);
        await GoToAsync(At(day));
        await SweepAsync();

        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "publish")).Status);
        await GoToAsync(At(day.AddDays(1)));
        await SweepAsync();

        var work = await WorkOfAsync(plan);
        Assert.Equal(2, work.Count);
        Assert.Equal(first, await ProcedureOfAsync(work[0]));
        Assert.Equal(second, await ProcedureOfAsync(work[1]));
        var revisions = (await ReadPlanAsync(plan)).GetProperty("revisions").EnumerateArray().ToList();
        Assert.Equal([second, first], revisions.Select(row => IdOf(row.GetProperty("procedure"))));
    }

    /// <summary>A planner of one site plans maintenance and does not keep the library.</summary>
    [Fact]
    public async Task APlanNamesItsProcedureByCodeAndTitleAndShowsNothingElseOfIt()
    {
        var procedure = await AddProcedureAsync(Code, versions: 1);
        var plan = await PlanAsync(Daily() with { ProcedureId = procedure });
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        Assert.Equal(
            HttpStatusCode.Forbidden, (await planner.PostAsync("procedures", new { code = "X", title = "X" })).Status);

        var shown = ProcedureIn(await planner.ReadAsync($"maintenance-plans/{plan}"), "current");

        Assert.Equal(["id", "code", "title"], shown.EnumerateObject().Select(field => field.Name));
        Assert.Equal((procedure, Code, Title), (IdOf(shown), TextOf(shown, "code"), TextOf(shown, "title")));
    }

    private static JsonElement ProcedureIn(JsonElement plan, string revision) =>
        plan.GetProperty(revision).GetProperty("procedure");

    private static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    private static void AssertRefused(Answer answer)
    {
        Assert.Equal(WrongTarget, answer.Refusal);
        Assert.Equal(["procedureId"], answer.Fields);
    }

    private static async Task AddVersionAsync(TestOrganization organization, Guid procedure, int number) =>
        await organization.ExecuteAsync(
            "INSERT INTO org.procedure_versions (tenant_id, id, procedure_id, number, title, description, definition, "
            + "published_at) VALUES ($1, gen_random_uuid(), $2, $3, 'Check', 'D', '{\"format\":1,\"sections\":[]}', now())",
            organization.Id, procedure, number);

    private async Task<Guid> UnusableAsync(string kind)
    {
        switch (kind)
        {
            case "draft":
                return await AddProcedureAsync(Code, versions: 0);
            case "archived":
                var archived = await AddProcedureAsync(Code, versions: 1);
                await ArchiveAsync(archived);
                return archived;
            case "foreign":
                var other = await TestOrganization.CreateAsync(Database);
                var stranger = new OrganizationClient(await Api.SignInAsync(other), other);
                var foreign = (await stranger.PostAsync("procedures", new { code = Code, title = Title })).Id;
                await AddVersionAsync(other, foreign, 1);
                return foreign;
            default:
                return Guid.NewGuid();
        }
    }

    private async Task<Guid> AddProcedureAsync(string code, int versions)
    {
        var created = await Planner.PostAsync("procedures", new { code, title = Title });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        for (var number = 1; number <= versions; number++)
        {
            await AddVersionAsync(Organization, created.Id, number);
        }

        return created.Id;
    }

    private async Task ArchiveAsync(Guid procedure) => Assert.Equal(
        HttpStatusCode.OK, (await Planner.PostAsync($"procedures/{procedure}/archive", new { version = 1 })).Status);

    private async Task<int> NumberAsync(Guid work) =>
        (await Planner.ReadAsync($"work-orders/{work}")).GetProperty("procedure").GetProperty("number").GetInt32();

    private async Task<Guid> ProcedureOfAsync(Guid work) =>
        (await Planner.ReadAsync($"work-orders/{work}")).GetProperty("procedure").GetProperty("procedureId").GetGuid();
}
