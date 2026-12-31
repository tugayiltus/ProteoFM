using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Each breach has one case, however often the worker looks and whoever comes first. Runs alone, because the worker takes the
/// obligations and events of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class EnvironmentBreachTests(DatabaseFixture database) : EnvironmentTestBase(database)
{
    private const string Breached = "EnvironmentBreached";
    private const string Ending = "EnvironmentDocumentEnding";

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.environment_obligations SET next_look_at = NULL WHERE next_look_at IS NOT NULL");
    }

    [Fact]
    public async Task AMissingRecordOpensOneCaseAlsoByTwoWorkers()
    {
        var id = await ObligationAsync();
        await LookAsync();
        Assert.Empty(await BreachesAsync(id));

        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await Task.WhenAll(LookAsync(), LookAsync());
        await LookAsync();

        var breach = Assert.Single(await BreachesAsync(id));
        Assert.Equal(("Late", Text(First)), (TextOf(breach, "kind"), TextOf(breach, "periodFirstDay")));
        var finding = await ReadFindingAsync(breach.GetProperty("findingId").GetGuid());
        Assert.Equal("Open", StateOf(finding));
        Assert.Equal(1L, await CasesAsync());
        Assert.Equal("Missing", (await StatesAsync(id))[0]);
        Assert.Single(await ToldAsync(Planner.Client, Breached));
        Assert.Empty(await ToldAsync(Technician.Client, Breached));
    }

    [Fact]
    public async Task TheNextPeriodOpensACaseOfItsOwn()
    {
        var id = await ObligationAsync();
        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();

        await PassAsync(TimeSpan.FromDays(Week));
        await LookAsync();

        Assert.Equal(
            [Text(First.AddDays(Week)), Text(First)],
            (await BreachesAsync(id)).Select(row => TextOf(row, "periodFirstDay")));
        Assert.Equal(2L, await CasesAsync());
    }

    [Fact]
    public async Task AWorkerThatStoodStillFindsEveryMissingPeriod()
    {
        var id = await ObligationAsync();
        await PassAsync(TimeSpan.FromDays((3 * Week) + Grace));

        await LookAsync();

        Assert.Equal(3, (await BreachesAsync(id)).Count);
    }

    [Fact]
    public async Task ARecordInTimeOpensNoCase()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 100);
        await RecordAsync(id, 40);

        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();

        Assert.Empty(await BreachesAsync(id));
    }

    [Fact]
    public async Task AValueOutsideOpensOneCaseWithItsInspection()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 50);

        var inspection = await RecordAsync(id, 80);
        var again = await StepAsync(Technician.Client, inspection, "submit");
        await LookAsync();

        Assert.NotEqual(HttpStatusCode.OK, again.Status);
        var breach = Assert.Single(await BreachesAsync(id));
        Assert.Equal("Threshold", TextOf(breach, "kind"));
        Assert.Equal(1L, await CasesAsync());
        Assert.Equal(
            breach.GetProperty("findingId").GetGuid(),
            Assert.Single(await FindingsOfAsync(inspection)).GetProperty("id").GetGuid());
        Assert.Single(await ToldAsync(Planner.Client, Breached));
    }

    [Fact]
    public async Task ALateValueOutsideHasOneCaseForEachBreach()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 50);
        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();

        await RecordAsync(id, 80);
        await LookAsync();

        Assert.Equal(["Late", "Threshold"], (await BreachesAsync(id)).Select(row => TextOf(row, "kind")).Order());
    }

    /// <summary>A person hands the late record in while the worker looks for what is missing.</summary>
    [Fact]
    public async Task APersonAndTheWorkerOpenOneCaseTogether()
    {
        var id = await ObligationAsync();
        await PassAsync(TimeSpan.FromDays(Week + Grace));
        var form = await FilledAsync(id, 40);

        var handIn = StepAsync(Technician.Client, form, "submit");
        await Task.WhenAll(handIn, LookAsync(), LookAsync());

        Done(await handIn);
        Assert.Equal("Late", TextOf(Assert.Single(await BreachesAsync(id)), "kind"));
        Assert.Equal(1L, await CasesAsync());
    }

    [Fact]
    public async Task TwoHandInsAtOnceJudgeOnce()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 50);
        var form = await FilledAsync(id, 80);

        var answers = await Task.WhenAll(
            StepAsync(Technician.Client, form, "submit"), StepAsync(Technician.Client, form, "submit"));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Single(await BreachesAsync(id));
        Assert.Equal(1L, await CasesAsync());
    }

    [Fact]
    public async Task ADocumentIsRemindedOfOnceAndOpensOneCaseAfterItsEnd()
    {
        const int Notice = 30;
        const int Morning = 6;
        var id = await ObligationAsync(("endsOn", null), ("periodEvery", 365));
        var until = Today.AddDays(60);
        var document = NewestDocument(await AddDocumentAsync(id, until)).GetProperty("id").GetGuid();
        await LookAsync();
        Assert.Empty(await ToldAsync(Planner.Client, Ending));

        await GoToAsync(until.AddDays(-Notice), Morning);
        await Task.WhenAll(LookAsync(), LookAsync());
        await LookAsync();
        var told = Assert.Single(await ToldAsync(Planner.Client, Ending));
        Assert.Equal(id, told.GetProperty("environmentObligationId").GetGuid());
        Assert.Empty(await BreachesAsync(id));

        await GoToAsync(until.AddDays(1), 0);
        await Task.WhenAll(LookAsync(), LookAsync());
        await LookAsync();
        var breach = Assert.Single(await BreachesAsync(id));
        Assert.Equal(("RenewalLapsed", document), (TextOf(breach, "kind"), breach.GetProperty("documentId").GetGuid()));
        Assert.Equal(1L, await CasesAsync());
    }

    [Fact]
    public async Task ADocumentEndsAtMostAHundredYearsAhead()
    {
        const int Years = 100;
        var id = await ObligationAsync();

        Assert.Equal(["validUntil"], (await AddDocumentAsync(id, DateOnly.MaxValue)).Fields);
        Assert.Equal(["validUntil"], (await AddDocumentAsync(id, Today.AddYears(Years).AddDays(1))).Fields);
        NewestDocument(await AddDocumentAsync(id, Today.AddYears(Years)));

        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();
        Assert.Equal("Late", TextOf(Assert.Single(await BreachesAsync(id)), "kind"));
    }

    /// <summary>The services refuse such a day, so it is written past them. The worker cannot calculate with it.</summary>
    [Fact]
    public async Task ADocumentThatFailsDoesNotHideALatePeriod()
    {
        var id = await ObligationAsync();
        var document = NewestDocument(await AddDocumentAsync(id, Today.AddDays(60))).GetProperty("id").GetGuid();
        await Organization.ExecuteAsync(
            "UPDATE org.environment_documents SET valid_until = 'infinity' WHERE id = $1", document);
        await PassAsync(TimeSpan.FromDays(Week + Grace));

        Assert.Contains(await LookAndLogAsync(), IsFault);
        Assert.Contains(await LookAndLogAsync(), IsFault);
        Assert.Equal(1L, await CasesAsync());

        // It stays due, so everything goes on as soon as the document is right again.
        await Organization.ExecuteAsync(
            "UPDATE org.environment_documents SET valid_until = $2 WHERE id = $1", document, Today.AddDays(60));
        await LookAsync();
        Assert.Equal("Late", TextOf(Assert.Single(await BreachesAsync(id)), "kind"));
    }

    [Fact]
    public async Task ARenewalSilencesTheOldDocument()
    {
        var id = await ObligationAsync(("periodEvery", 365));
        var until = Today.AddDays(60);
        var old = NewestDocument(await AddDocumentAsync(id, until)).GetProperty("id").GetGuid();
        Assert.Equal(["validUntil"], (await AddDocumentAsync(id, until, old)).Fields);
        NewestDocument(await AddDocumentAsync(id, until: null, old));
        Assert.Equal(
            (HttpStatusCode.Conflict, "environment.already_renewed"), (await AddDocumentAsync(id, until: null, old)).Refusal);

        await GoToAsync(until.AddDays(1), 0);
        await LookAsync();

        Assert.Empty(await BreachesAsync(id));
        Assert.Empty(await ToldAsync(Planner.Client, Ending));
    }

    [Fact]
    public async Task APersonWhoMayNotSeeTheObligationHearsNothing()
    {
        var id = await ObligationAsync();
        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();

        // The right goes between the breach and its delivery.
        await TakePlanningFromPlannerAsync();

        Assert.Empty(await ToldAsync(Planner.Client, Breached));
        Assert.Single(await BreachesAsync(id));
    }

    [Fact]
    public async Task AnOldNoticeNoLongerNamesTheObligationWithoutTheRight()
    {
        var id = await ObligationAsync();
        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();
        var before = Assert.Single(await ToldAsync(Planner.Client, Breached));
        Assert.Equal(id, before.GetProperty("environmentObligationId").GetGuid());
        Assert.NotNull(TextOf(before, "title"));

        await TakePlanningFromPlannerAsync();

        var after = Assert.Single(await ToldAsync(Planner.Client, Breached));
        Assert.Equal(JsonValueKind.Null, after.GetProperty("environmentObligationId").ValueKind);
        Assert.Null(TextOf(after, "title"));
    }

    /// <summary>The rule of the organization holds for a case of the worker as well, with the rights of the worker.</summary>
    [Fact]
    public async Task TheWorkerOpensCorrectiveWorkByTheRule()
    {
        var rule = await Admin.PutAsync("finding-rule", new { version = 0, automaticWork = "EveryFailure" });
        Assert.True(rule.Status == HttpStatusCode.OK, $"rule: {rule.Status} {rule.Body}");
        var id = await ObligationAsync();

        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();
        await LookAsync();

        var breach = Assert.Single(await BreachesAsync(id));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.findings WHERE id = $1 AND corrective_work_order_id IS NOT NULL",
            breach.GetProperty("findingId").GetGuid()));
    }

    /// <summary>Where nobody has the role of a planner, whoever plans by an own role is told.</summary>
    [Fact]
    public async Task AnOwnRoleThatPlansHearsOfABreach()
    {
        var clerk = await SignInAsync("clerk", Role.Requester);
        var guest = await SignInAsync("guest", Role.Requester);
        await GiveOwnRoleAsync(clerk, "Environment", nameof(Permission.ViewWorkOrders), nameof(Permission.ManageWorkOrders));
        await ObligationAsync();
        await TakePlanningFromPlannerAsync();

        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();

        Assert.Single(await ToldAsync(clerk.Client, Breached));
        Assert.Empty(await ToldAsync(guest.Client, Breached));
    }

    /// <summary>The policies hold also for a query that forgets the vendor.</summary>
    [Fact]
    public async Task TheDatabaseHidesTheEnvironmentFromAVendor()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 50);
        var added = await AddDocumentAsync(id, until: null);
        Assert.True(added.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"document: {added.Status} {added.Body}");
        await PassAsync(TimeSpan.FromDays(Week + Grace));
        await LookAsync();
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);

        foreach (var table in new[]
        {
            "environment_obligations", "environment_thresholds", "environment_periods", "environment_breaches",
            "environment_documents",
        })
        {
            Assert.NotEqual(0L, await CountAsync(connection, table, vendor: null));
            Assert.Equal(0L, await CountAsync(connection, table, Guid.CreateVersion7()));
        }
    }

    private async Task<long> CountAsync(NpgsqlConnection connection, string table, Guid? vendor)
    {
        await using var enter = new NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true), set_config('app.vendor_id', $2, true)", connection)
        {
            Parameters = { new() { Value = $"{Organization.Id}" }, new() { Value = $"{vendor}" } },
        };
        await enter.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM org.{table}", connection);
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    private Task GoToAsync(DateOnly day, int hour) =>
        PassAsync(new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero) - Api.Clock.GetUtcNow());

    private async Task<object?> CasesAsync() => await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.findings WHERE tenant_id = $1", Organization.Id);

    private async Task TakePlanningFromPlannerAsync() => await Organization.ExecuteAsync(
        "UPDATE identity.role_assignments SET role = 'Requester' WHERE membership_id = $1", Planner.Member);
}
