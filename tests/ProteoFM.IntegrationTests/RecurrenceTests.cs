using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due rules of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class RecurrenceTests(DatabaseFixture database) : IAsyncLifetime
{
    private const int Morning = 360;
    private const int Evening = 1080;
    private const string TechnicianName = "tech";

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private OrganizationClient technician = null!;
    private Guid member;
    private Guid workType;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string TechnicianEmail => $"{TechnicianName}@{organization.Slug}.test";

    private DateTimeOffset Today => new(api.Clock.GetUtcNow().Date, TimeSpan.Zero);

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        await organization.AddMemberAsync(TechnicianEmail, Role.Technician);
        await SignInAsync();
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
        member = await admin.MemberAsync(TechnicianEmail);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task AHundredBrokenRulesDoNotKeepTheOthersOut()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        await CopyBrokenAsync(source, 100);
        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        try
        {
            await SweepAsync(failures: 100);
        }
        finally
        {
            await organization.ExecuteAsync(
                "DELETE FROM org.work_order_recurrences WHERE tenant_id = $1 AND unit = 'Nothing'", organization.Id);
        }

        Assert.Single(await MadeFromAsync(source));
    }

    [Fact]
    public async Task ARuleByCalendarMakesWorkOnItsDayWhateverHappensToTheEarlierWork()
    {
        var source = await CreateAsync();
        var set = await SetAsync(source, ByCalendar());

        Assert.Equal(HttpStatusCode.OK, set.Status);
        Assert.Equal(1, set.Version);
        Assert.Equal(Today.AddDays(1).AddMinutes(Morning), set.Body.GetProperty("nextAt").GetDateTimeOffset());
        await SweepAsync();
        Assert.Empty(await MadeFromAsync(source));

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();
        await SweepAsync();

        var made = Assert.Single(await MadeFromAsync(source));
        var work = await admin.ReadAsync($"work-orders/{made}");
        Assert.Equal("Assigned", work.GetProperty("status").GetString());
        Assert.Equal("Pump", work.GetProperty("title").GetString());
        Assert.Equal("What has to be done.", work.GetProperty("description").GetString());
        Assert.Equal("High", work.GetProperty("priority").GetString());
        Assert.Equal(45, work.GetProperty("estimateMinutes").GetInt32());
        Assert.Equal(JsonValueKind.Null, work.GetProperty("dueAt").ValueKind);
        var rule = await ReadAsync(source);
        Assert.Equal(Today.AddDays(1).AddMinutes(Morning), rule.GetProperty("nextAt").GetDateTimeOffset());
        Assert.Equal(made, rule.GetProperty("latestId").GetGuid());
        Assert.Equal(1L, await CountAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 AND actor_user_id IS NULL "
            + "AND action = 'work_order.recurred'", made));
    }

    [Fact]
    public async Task ARuleByClosingWaitsForTheClosing()
    {
        var source = await CreateAsync();
        Assert.Equal(
            JsonValueKind.Null, (await SetAsync(source, ByClosing())).Body.GetProperty("nextAt").ValueKind);
        await GoToAsync(Today.AddDays(5));
        await SweepAsync();
        Assert.Empty(await MadeFromAsync(source));

        await CloseAsync(source);

        var next = (await ReadAsync(source)).GetProperty("nextAt").GetDateTimeOffset();
        Assert.Equal(Today.AddDays(2), next);
        await GoToAsync(next);
        await SweepAsync();
        var made = Assert.Single(await MadeFromAsync(source));

        // Only the closing of the latest work counts.
        await GoToAsync(Today.AddDays(9));
        await SweepAsync();
        Assert.Single(await MadeFromAsync(source));
        await CloseAsync(made);
        await GoToAsync(Today.AddDays(2));
        await SweepAsync();
        Assert.Equal(2, (await MadeFromAsync(source)).Count);
    }

    [Fact]
    public async Task ReopeningAndCancellingReachARuleByClosing()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByClosing());
        await CloseAsync(source);
        await MoveAsync(admin, source, "reopen", version => new { version, reason = "It leaks again." });

        Assert.Equal(JsonValueKind.Null, (await ReadAsync(source)).GetProperty("nextAt").ValueKind);

        await MoveAsync(admin, source, "cancel", version => new { version, reason = "Gone." });
        Assert.Equal("Finished", (await ReadAsync(source)).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task ARuleByCalendarGoesOnAfterACancelledWork()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        await MoveAsync(admin, source, "cancel", version => new { version, reason = "Not today." });

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        Assert.Single(await MadeFromAsync(source));
    }

    [Fact]
    public async Task ThreeMissedDaysGiveOnePieceOfWork()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());

        await GoToAsync(Today.AddDays(3).AddMinutes(Morning + 1));
        await SweepAsync();
        await SweepAsync();

        Assert.Single(await MadeFromAsync(source));
        Assert.Equal(
            Today.AddDays(1).AddMinutes(Morning),
            (await ReadAsync(source)).GetProperty("nextAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task TwoWorkersMakeOnePieceOfWork()
    {
        var sources = new List<Guid>();
        for (var number = 0; number < 12; number++)
        {
            sources.Add(await CreateAsync());
            await SetAsync(sources[^1], ByCalendar());
        }

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();

        foreach (var source in sources)
        {
            Assert.Single(await MadeFromAsync(source));
        }
    }

    [Theory]
    [InlineData("every", 0, 360, "every")]
    [InlineData("every", 366, 360, "every")]
    [InlineData("Calendar", 1, null, "localMinute")]
    [InlineData("Calendar", 1, -1, "localMinute")]
    [InlineData("Calendar", 1, 1440, "localMinute")]
    [InlineData("Closing", 1, 360, "localMinute")]
    public async Task WrongRulesAreRefused(string mode, int every, int? localMinute, string field)
    {
        var source = await CreateAsync();

        var answer = await admin.PutAsync($"work-orders/{source}/recurrence", new
        {
            version = 0,
            mode = mode == "every" ? "Calendar" : mode,
            unit = "Day",
            every,
            localMinute,
        });

        Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
        Assert.Equal([field], answer.Fields);
        Assert.Equal(0, (await ReadAsync(source)).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task TheLimitsAreAllowed()
    {
        Assert.Equal(HttpStatusCode.OK, (await SetAsync(await CreateAsync(), ByCalendar(every: 365, minute: 1439))).Status);
        Assert.Equal(HttpStatusCode.OK, (await SetAsync(await CreateAsync(), ByCalendar(every: 1, minute: 0))).Status);
    }

    [Fact]
    public async Task ARuleEndsAfterItsLastDay()
    {
        var source = await CreateAsync();
        var early = await SetAsync(source, ByCalendar(endsOn: Today));
        Assert.Equal((HttpStatusCode.BadRequest, "endsOn"), (early.Status, Assert.Single(early.Fields)));
        await SetAsync(source, ByCalendar(endsOn: Today.AddDays(1)));

        await GoToAsync(Today.AddDays(4));
        await SweepAsync();
        await GoToAsync(Today.AddDays(2));
        await SweepAsync();

        Assert.Single(await MadeFromAsync(source));
        var rule = await ReadAsync(source);
        Assert.Equal("Finished", rule.GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, rule.GetProperty("nextAt").ValueKind);
    }

    [Fact]
    public async Task AStoppedRuleMakesNothingAndCanBeSetAgain()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());

        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await admin.PostAsync($"work-orders/{source}/recurrence/stop", new { version = 2 })).Refusal);
        var stopped = await admin.PostAsync($"work-orders/{source}/recurrence/stop", new { version = 1 });

        Assert.Equal("Stopped", stopped.Body.GetProperty("outcome").GetString());
        Assert.Equal(
            (HttpStatusCode.Conflict, "work_order.wrong_status"),
            (await admin.PostAsync($"work-orders/{source}/recurrence/stop", new { version = 1 })).Refusal);
        await GoToAsync(Today.AddDays(2));
        await SweepAsync();
        Assert.Empty(await MadeFromAsync(source));
        Assert.Equal(2, (await SetAsync(source, ByCalendar(), 1)).Version);
    }

    [Fact]
    public async Task AChangedRuleIsANewVersion()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        var before = await VersionOneAsync(source);

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await SetAsync(source, ByCalendar(every: 2))).Refusal);
        var changed = await SetAsync(source, ByCalendar(every: 2), 1);

        Assert.Equal(2, changed.Version);
        Assert.Equal(
            Today.AddDays(2).AddMinutes(Morning), changed.Body.GetProperty("nextAt").GetDateTimeOffset());
        Assert.Equal(before, await VersionOneAsync(source));
        Assert.Equal(1L, await CountAsync(
            "SELECT count(*) FROM org.work_order_recurrences WHERE source_id = $1 AND number = 1 AND outcome = 'Replaced'",
            source));
        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();
        Assert.Empty(await MadeFromAsync(source));
    }

    [Fact]
    public async Task TheDatabaseKeepsAVersionThatNoLongerCounts()
    {
        await SetAsync(await CreateAsync(), ByCalendar());
        var stopped = await CreateAsync();
        await SetAsync(stopped, ByCalendar());
        await admin.PostAsync($"work-orders/{stopped}/recurrence/stop", new { version = 1 });
        await using var connection = await DatabaseFixture.OpenAsync(database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT set_config('app.tenant_id', $1, true)", connection);
        command.Parameters.AddWithValue(organization.Id.ToString());
        await command.ExecuteNonQueryAsync(Token);
        await using var change = new Npgsql.NpgsqlCommand(
            "UPDATE org.work_order_recurrences SET latest_id = source_id", connection);

        Assert.Equal(1, await change.ExecuteNonQueryAsync(Token));
    }

    [Fact]
    public async Task EveryPieceOfWorkLeadsToTheSameRule()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();
        var made = Assert.Single(await MadeFromAsync(source));

        var changed = await SetAsync(made, ByCalendar(every: 7), 1);

        Assert.Equal((source, 2), (changed.Body.GetProperty("sourceId").GetGuid(), changed.Version));
        Assert.Equal(1L, await CountAsync(
            "SELECT count(*) FROM org.work_order_recurrences WHERE tenant_id = $1 AND ended_at IS NULL", organization.Id));
    }

    [Fact]
    public async Task OnlyAPlannerSetsARuleAndOnlyForWorkThatExists()
    {
        var source = await CreateAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await SetAsync(source, ByCalendar(), person: technician)).Status);
        Assert.Equal(HttpStatusCode.OK, (await technician.GetAsync($"work-orders/{source}/recurrence")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SetAsync(Guid.NewGuid(), ByCalendar())).Status);

        await MoveAsync(admin, source, "cancel", version => new { version, reason = "Gone." });
        Assert.Equal((HttpStatusCode.Conflict, "work_order.wrong_status"), (await SetAsync(source, ByCalendar())).Refusal);
    }

    [Fact]
    public async Task ARuleByClosingFollowsTheChosenWorkWhenTheLatestIsCancelled()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByClosing());
        await CloseAsync(source);
        await GoToAsync(Today.AddDays(3));
        await SweepAsync();
        var latest = Assert.Single(await MadeFromAsync(source));
        await MoveAsync(admin, latest, "cancel", version => new { version, reason = "Not needed." });

        var set = await SetAsync(source, ByClosing(), 1);

        // Closed three days ago, so the fourth day is the first that was not made.
        Assert.Equal((HttpStatusCode.OK, 2), (set.Status, set.Version));
        Assert.Equal(source, set.Body.GetProperty("latestId").GetGuid());
        Assert.Equal(Today.AddDays(1), Midnight(set.Body.GetProperty("nextAt").GetDateTimeOffset()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ANewVersionDoesNotRepeatADayThatWasMade(bool isStoppedFirst)
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();
        if (isStoppedFirst)
        {
            await admin.PostAsync($"work-orders/{source}/recurrence/stop", new { version = 1 });
        }

        var set = await SetAsync(source, ByCalendar(minute: Evening), 1);

        Assert.Equal(
            Today.AddDays(1).AddMinutes(Evening), set.Body.GetProperty("nextAt").GetDateTimeOffset());
        await GoToAsync(Today.AddMinutes(Evening));
        await SweepAsync();
        Assert.Single(await MadeFromAsync(source));
        await GoToAsync(Today.AddDays(1).AddMinutes(Evening));
        await SweepAsync();
        Assert.Equal(2, (await MadeFromAsync(source)).Count);
    }

    [Fact]
    public async Task ARuleCountsFromTheDueDay()
    {
        var source = await CreateAsync(dueAt: Today.AddDays(3).AddHours(10));

        var set = await SetAsync(source, ByCalendar(every: 7));

        Assert.Equal(
            Today.AddDays(10).AddMinutes(Morning), set.Body.GetProperty("nextAt").GetDateTimeOffset());
    }

    [Theory]
    [InlineData("0001-01-02T00:00:00Z", 0)]
    [InlineData("9999-12-30T00:00:00Z", 10)]
    public async Task AnExtremeDueDateStillGivesANearDay(string dueAt, int years)
    {
        var source = await CreateAsync(dueAt: DateTimeOffset.Parse(dueAt, CultureInfo.InvariantCulture));

        var set = await SetAsync(source, ByCalendar());

        Assert.Equal(HttpStatusCode.OK, set.Status);
        var next = set.Body.GetProperty("nextAt").GetDateTimeOffset();
        Assert.InRange(next, Today.AddYears(years), Today.AddYears(years).AddDays(2));
    }

    [Theory]
    [InlineData("change")]
    [InlineData("stop")]
    public async Task APersonWaitsForTheWorkerThatHoldsTheRule(string way)
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await using var blocker = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await HoldNumbersAsync(blocker);

        // The worker holds the rule and waits for a number. The person waits for the worker.
        var sweep = SweepAsync();
        await WaitForAsync(blocker, "pg_backend_pid() = ANY(pg_blocking_pids(waiting.pid))");
        var change = way == "change"
            ? SetAsync(source, ByCalendar(minute: Evening), 1)
            : admin.PostAsync($"work-orders/{source}/recurrence/stop", new { version = 1 });
        await WaitForAsync(
            blocker,
            "EXISTS (SELECT 1 FROM unnest(pg_blocking_pids(waiting.pid)) AS worker "
            + "WHERE pg_backend_pid() = ANY(pg_blocking_pids(worker)))");
        await transaction.CommitAsync(Token);
        await sweep;
        var answer = await change;

        Assert.Equal(HttpStatusCode.OK, answer.Status);
        var made = Assert.Single(await MadeFromAsync(source));
        var rule = await ReadAsync(source);
        Assert.Equal(made, rule.GetProperty("latestId").GetGuid());
        if (way == "change")
        {
            Assert.Equal(
                Today.AddDays(1).AddMinutes(Evening), rule.GetProperty("nextAt").GetDateTimeOffset());
        }
        else
        {
            Assert.Equal("Stopped", rule.GetProperty("outcome").GetString());
        }

        await GoToAsync(Today.AddMinutes(Evening));
        await SweepAsync();
        Assert.Single(await MadeFromAsync(source));
    }

    [Theory]
    [InlineData("locations")]
    [InlineData("assets")]
    public async Task ARuleEndsWhenItsPlaceOrAssetIsOutOfUse(string table)
    {
        var place = await AddLocationAsync("A");
        var source = await CreateAsync(assetId: await AddAssetAsync(place));
        await SetAsync(source, ByCalendar());
        await organization.ExecuteAsync(
            table == "assets"
                ? "UPDATE org.assets SET is_active = false WHERE tenant_id = $1"
                : "UPDATE org.locations SET is_active = false WHERE tenant_id = $1 AND kind = 'Building'",
            organization.Id);

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        Assert.Empty(await MadeFromAsync(source));
        Assert.Equal("Finished", (await ReadAsync(source)).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task ACopyTakesThePresentPlaceOfItsAsset()
    {
        var (old, present) = (await AddLocationAsync("A"), await AddLocationAsync("B"));
        var asset = await AddAssetAsync(old);
        var source = await CreateAsync(assetId: asset);
        await SetAsync(source, ByCalendar());
        await organization.ExecuteAsync("UPDATE org.assets SET location_id = $2 WHERE id = $1", asset, present);
        await organization.ExecuteAsync("UPDATE org.locations SET is_active = false WHERE id = $1", old);

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        var made = Assert.Single(await MadeFromAsync(source));
        Assert.Equal(1L, await CountAsync(
            $"SELECT count(*) FROM org.work_orders WHERE id = $1 AND location_id = '{present}' AND asset_id = '{asset}'",
            made));
    }

    [Fact]
    public async Task ARuleEndsWhenItsAssetIsInAnotherSite()
    {
        var asset = await AddAssetAsync(await AddLocationAsync("A"));
        var source = await CreateAsync(assetId: asset);
        await SetAsync(source, ByCalendar());
        await organization.ExecuteAsync(
            "UPDATE org.assets SET facility_id = $2, location_id = NULL WHERE id = $1",
            asset, await admin.AddFacilityAsync("WEST"));

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        Assert.Empty(await MadeFromAsync(source));
        Assert.Equal("Finished", (await ReadAsync(source)).GetProperty("outcome").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATeamOrDepartmentOutOfUseIsLeftOut(bool isActive)
    {
        var team = (await admin.PostAsync("teams", new { facilityId = organization.FacilityId, name = "Water" })).Id;
        var department = (await admin.PostAsync("departments", new { code = "D", name = "D" })).Id;
        var ofTeam = await CreateAsync(assignment: new { teamId = team });
        var ofDepartment = await CreateAsync(assignment: new { departmentId = department });
        await SetAsync(ofTeam, ByCalendar());
        await SetAsync(ofDepartment, ByCalendar());
        await SetActiveAsync("teams", team, isActive);
        await SetActiveAsync("departments", department, isActive);

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        var expected = isActive ? 1L : 0L;
        Assert.Equal(expected, await CountAsync(
            "SELECT count(team_id) FROM org.work_orders WHERE id = $1", Assert.Single(await MadeFromAsync(ofTeam))));
        Assert.Equal(expected, await CountAsync(
            "SELECT count(department_id) FROM org.work_orders WHERE id = $1",
            Assert.Single(await MadeFromAsync(ofDepartment))));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACategoryOutOfUseIsLeftOutButAWorkTypeStays(bool isActive)
    {
        var category = (await admin.PostAsync("request-categories", new { name = "Heating", priority = "High" })).Id;
        var source = await CreateAsync(categoryId: category);
        await SetAsync(source, ByCalendar());
        await SetActiveAsync("request_categories", category, isActive);
        await SetActiveAsync("work_types", workType, isActive);

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        var made = Assert.Single(await MadeFromAsync(source));
        Assert.Equal(isActive ? 1L : 0L, await CountAsync(
            "SELECT count(category_id) FROM org.work_orders WHERE id = $1", made));
        Assert.Equal(1L, await CountAsync(
            $"SELECT count(*) FROM org.work_orders WHERE id = $1 AND work_type_id = '{workType}'", made));
    }

    [Fact]
    public async Task ThePersonWhoLeftGetsNoNewWork()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        await organization.DeactivateMemberAsync(TechnicianEmail);

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning), signIn: false);
        await SweepAsync();

        var made = Assert.Single(await MadeFromAsync(source));
        Assert.Equal(1L, await CountAsync(
            "SELECT count(*) FROM org.work_orders WHERE id = $1 AND status = 'Open' AND assignee_id IS NULL", made));
    }

    [Fact]
    public async Task ARuleEndsWhenItsSiteIsClosed()
    {
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());
        await organization.ExecuteAsync("UPDATE org.facilities SET is_active = false WHERE id = $1", organization.FacilityId);

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        Assert.Empty(await MadeFromAsync(source));
        Assert.Equal("Finished", (await ReadAsync(source)).GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task NewWorkStartsItsClock()
    {
        await PublishPolicyAsync();
        var source = await CreateAsync();
        await SetAsync(source, ByCalendar());

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        var made = Assert.Single(await MadeFromAsync(source));
        Assert.Equal(1L, await CountAsync(
            "SELECT count(*) FROM org.sla_periods WHERE work_order_id = $1 AND resolution_due_at IS NOT NULL", made));
    }

    /// <summary>Repeated work is new work, so it asks the newest questions. The source keeps its own.</summary>
    [Fact]
    public async Task RepeatedWorkTakesTheNewestVersionOfTheProcedureEvenWhenThatIsArchived()
    {
        const string AddVersion =
            "INSERT INTO org.procedure_versions (tenant_id, id, procedure_id, number, title, description, definition, "
            + "published_at) VALUES ($1, gen_random_uuid(), $2, $3, 'Check', 'D', '{\"format\":1,\"sections\":[]}', now())";
        var procedure = (await admin.PostAsync("procedures", new { code = "P", title = "Check" })).Id;
        await organization.ExecuteAsync(AddVersion, organization.Id, procedure, 1);
        var source = await CreateAsync();
        var bound = await admin.PutAsync(
            $"work-orders/{source}/procedure", new { version = 1, procedure = new { procedureId = procedure } });
        Assert.Equal(HttpStatusCode.OK, bound.Status);
        await SetAsync(source, ByCalendar());
        await organization.ExecuteAsync(AddVersion, organization.Id, procedure, 2);
        Assert.Equal(
            HttpStatusCode.OK, (await admin.PostAsync($"procedures/{procedure}/archive", new { version = 1 })).Status);

        await GoToAsync(Today.AddDays(1).AddMinutes(Morning));
        await SweepAsync();

        var made = Assert.Single(await MadeFromAsync(source));
        Assert.Equal(2, await NumberAsync(made));
        Assert.Equal(1, await NumberAsync(source));

        async Task<int> NumberAsync(Guid id) =>
            (await admin.ReadAsync($"work-orders/{id}")).GetProperty("procedure").GetProperty("number").GetInt32();
    }

    [Fact]
    public async Task TheWorkerSeesOnlyWaitingRulesOfOtherOrganizations()
    {
        await SetAsync(await CreateAsync(), ByClosing());
        await SetAsync(await CreateAsync(), ByCalendar());
        await using var source = Npgsql.NpgsqlDataSource.Create(database.WorkerConnection);
        await using var command = source.CreateCommand(
            "SELECT count(*) FILTER (WHERE next_at IS NOT NULL), count(*) FILTER (WHERE next_at IS NULL) "
            + "FROM org.work_order_recurrences");

        await using var reader = await command.ExecuteReaderAsync(Token);

        Assert.True(await reader.ReadAsync(Token));
        Assert.True(reader.GetInt64(0) >= 1);
        Assert.Equal(0, reader.GetInt64(1));
    }

    private static RuleBody ByCalendar(int every = 1, int minute = Morning, DateTimeOffset? endsOn = null) => new(
        "Calendar", every, minute, endsOn is { } day ? DateOnly.FromDateTime(day.UtcDateTime) : null);

    private static RuleBody ByClosing() => new("Closing", 2, null, null);

    private static DateTimeOffset Midnight(DateTimeOffset time) => new(time.UtcDateTime.Date, TimeSpan.Zero);

    private static async Task WaitForAsync(Npgsql.NpgsqlConnection blocker, string condition)
    {
        await using var search = new Npgsql.NpgsqlCommand(
            $"SELECT EXISTS (SELECT 1 FROM pg_stat_activity AS waiting WHERE {condition})", blocker);
        // Inside a transaction the list of connections stays as it was first read, so a later connection would be missing.
        await using var forget = new Npgsql.NpgsqlCommand("SELECT pg_stat_clear_snapshot()", blocker);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!(bool)(await search.ExecuteScalarAsync(limit.Token))!)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);
            await forget.ExecuteNonQueryAsync(limit.Token);
        }
    }

    /// <summary>Whoever needs a number of this organization has to wait, also in a test around New Year.</summary>
    private async Task HoldNumbersAsync(Npgsql.NpgsqlConnection blocker)
    {
        await using var hold = new Npgsql.NpgsqlCommand(
            "INSERT INTO org.work_order_counters AS counter (tenant_id, year, last) "
            + "SELECT $1, year, 1 FROM generate_series($2, $2 + 1) AS year "
            + "ON CONFLICT (tenant_id, year) DO UPDATE SET last = counter.last", blocker);
        hold.Parameters.AddWithValue(organization.Id);
        hold.Parameters.AddWithValue(Today.Year - 1);
        await hold.ExecuteNonQueryAsync(Token);
    }

    private async Task<Guid> AddLocationAsync(string code)
    {
        var created = await admin.PostAsync(
            "locations", new { kind = "Building", parentId = organization.FacilityId, code, name = code });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<Guid> AddAssetAsync(Guid locationId)
    {
        var category = await admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var created = await admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = organization.FacilityId,
            locationId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private Task<object?> SetActiveAsync(string table, Guid id, bool isActive) => organization.ExecuteAsync(
        $"UPDATE org.{table} SET is_active = $2 WHERE id = $1", id, isActive);

    private Task<Answer> SetAsync(Guid id, RuleBody rule, int version = 0, OrganizationClient? person = null) =>
        (person ?? admin).PutAsync($"work-orders/{id}/recurrence", new
        {
            version,
            mode = rule.Mode,
            unit = "Day",
            every = rule.Every,
            localMinute = rule.LocalMinute,
            endsOn = rule.EndsOn,
        });

    private Task<JsonElement> ReadAsync(Guid id) => admin.ReadAsync($"work-orders/{id}/recurrence");

    private async Task<long> CountAsync(string sql, Guid id) => (long)(await organization.ExecuteAsync(sql, id))!;

    private async Task<string> VersionOneAsync(Guid source) => (string)(await organization.ExecuteAsync(
        "SELECT concat_ws(' ', mode, unit, every, local_minute, ends_on, anchor_on, created_by, created_at) "
        + "FROM org.work_order_recurrences WHERE source_id = $1 AND number = 1", source))!;

    private async Task<IReadOnlyList<Guid>> MadeFromAsync(Guid source) => (Guid[])(await organization.ExecuteAsync(
        "SELECT coalesce(array_agg(id ORDER BY created_at), '{}') FROM org.work_orders WHERE recurs_from_id = $1",
        source))!;

    /// <summary>Sessions do not last that long, so the people sign in again.</summary>
    private async Task GoToAsync(DateTimeOffset time, bool signIn = true)
    {
        api.Clock.Advance(time - api.Clock.GetUtcNow());
        if (signIn)
        {
            await SignInAsync();
        }
    }

    private async Task SignInAsync()
    {
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        technician = new OrganizationClient(await api.SignInAsync(organization, TechnicianEmail), organization);
    }

    private async Task CloseAsync(Guid id)
    {
        await MoveAsync(technician, id, "start", version => new { version });
        await MoveAsync(technician, id, "submit", version => new { version, solution = "New seal." });
        await MoveAsync(admin, id, "close", version => new { version });
    }

    private async Task MoveAsync(OrganizationClient person, Guid id, string step, Func<int, object> body)
    {
        var version = (int)(await organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", id))!;
        Assert.Equal(HttpStatusCode.OK, (await person.PostAsync($"work-orders/{id}/{step}", body(version))).Status);
    }

    private async Task<Guid> CreateAsync(
        DateTimeOffset? dueAt = null, Guid? assetId = null, Guid? categoryId = null, object? assignment = null)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = organization.FacilityId,
            workTypeId = workType,
            priority = "High",
            title = "Pump",
            description = "What has to be done.",
            dueAt = dueAt ?? api.Clock.GetUtcNow(),
            estimateMinutes = 45,
            assetId,
            categoryId,
            assignment = assignment ?? new { assigneeId = member },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    /// <summary>Copies a source with its rule, an hour earlier for the worker and with a unit that nobody knows.</summary>
    private async Task CopyBrokenAsync(Guid source, int count) => await organization.ExecuteAsync(
        """
        WITH copies AS MATERIALIZED (SELECT gen_random_uuid() AS id, step FROM generate_series(1, $2) AS step),
        works AS (
            INSERT INTO org.work_orders
            SELECT (jsonb_populate_record(work, jsonb_build_object(
                'id', copies.id, 'sequence', work.sequence + 1000 + copies.step))).*
            FROM org.work_orders AS work, copies WHERE work.id = $1)
        INSERT INTO org.work_order_recurrences
        SELECT (jsonb_populate_record(rule, jsonb_build_object(
            'id', gen_random_uuid(), 'source_id', copies.id, 'latest_id', copies.id, 'unit', 'Nothing',
            'next_at', rule.next_at - interval '1 hour'))).*
        FROM org.work_order_recurrences AS rule, copies WHERE rule.source_id = $1
        """, source, count);

    private async Task PublishPolicyAsync()
    {
        var calendar = (await admin.PostAsync("sla/calendars", new
        {
            name = "Always",
            timeZone = "UTC",
            hours = Enum.GetNames<DayOfWeek>().Select(day => new { day, fromMinute = 0, toMinute = 1440 }),
            holidays = Array.Empty<string>(),
        })).Id;
        await admin.PostAsync($"sla/calendars/{calendar}/publish", new { version = 1 });
        var policy = (await admin.PostAsync("sla/policies", new
        {
            calendarSeriesId = calendar,
            targets = new[] { new { priority = "High", responseMinutes = 30, resolutionMinutes = 120 } },
            pausingReasons = Array.Empty<string>(),
        })).Id;
        Assert.Equal(
            HttpStatusCode.OK, (await admin.PostAsync($"sla/policies/{policy}/publish", new { version = 1 })).Status);
    }

    /// <param name="failures">How many rules the worker cannot handle.</param>
    private async Task SweepAsync(int failures = 0)
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<RecurrenceSweep>().RunAsync(Token);
        var failed = logs.Lines.Where(line => line.Contains("could not be repeated", StringComparison.Ordinal)).ToList();
        Assert.True(failed.Count == failures, string.Join('\n', failed));
    }

    private sealed record RuleBody(string Mode, int Every, int? LocalMinute, DateOnly? EndsOn);
}
