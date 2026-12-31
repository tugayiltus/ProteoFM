using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class TrialTests(DatabaseFixture database) : TrialTestBase(database)
{
    [Fact]
    public async Task ATrialHasItsDatesFromTheStart()
    {
        var before = await Admin.ReadAsync("entitlement");
        var started = await StartAsync();

        Assert.Equal("Available", TextOf(before, "state"));
        Assert.True(before.GetProperty("administration").GetProperty("canStart").GetBoolean());
        Assert.Equal(Days, before.GetProperty("administration").GetProperty("trialDays").GetInt32());
        Assert.Equal(90, before.GetProperty("administration").GetProperty("keepDataDays").GetInt32());
        Assert.Equal("Running", TextOf(started, "state"));
        var end = started.GetProperty("endsAt").GetDateTimeOffset();
        Assert.Equal(started.GetProperty("startedAt").GetDateTimeOffset().AddDays(Days), end);
        Assert.Equal(end.AddDays(90), started.GetProperty("dataKeptUntil").GetDateTimeOffset());
        Assert.False(started.GetProperty("administration").GetProperty("canStart").GetBoolean());
        Assert.True(started.GetProperty("administration").GetProperty("canAddSamples").GetBoolean());
    }

    [Fact]
    public async Task ARepeatAndTwoStartsAtOnceGiveOneTrial()
    {
        var second = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        await using var held = await HeldOrganization.HoldAsync(Database, Organization);

        var starts = new[] { Admin.PostAsync("trials", new { }), second.PostAsync("trials", new { }) };
        await held.CommitWhenBlockedAsync();
        var answers = await Task.WhenAll(starts);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var repeated = await StartAsync();

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.All(answers, answer => Assert.Equal(TextOf(repeated, "endsAt"), TextOf(answer.Body, "endsAt")));
        Assert.Equal(1, await CountAsync("identity.trial_periods"));
        Assert.Equal(1, await CountAsync("platform.audit_events", "action = 'trial.started'"));
    }

    [Theory]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task OnlyAnAdministratorStartsATrial(Role role)
    {
        var person = await SignInAsync("person", role);

        var refused = (HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal(refused, (await person.Client.PostAsync("trials", new { })).Refusal);
        Assert.Equal(refused, (await person.Client.PostAsync("samples", new { })).Refusal);
        Assert.Equal(refused, (await person.Client.DeleteAsync("samples")).Refusal);
        await StartAsync();
        var seen = await person.Client.ReadAsync("entitlement");
        Assert.Equal("Running", TextOf(seen, "state"));
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("administration").ValueKind);
        Assert.Equal(1, await CountAsync("identity.trial_periods"));
        Assert.Equal(0, await CountAsync("identity.sample_sets"));
    }

    [Fact]
    public async Task AtTheEndRealDataStaysAndPeopleSignInAndRead()
    {
        var work = await CreateWorkAsync();
        await StartAsync();
        var (people, sites, orders) = (await CountAsync("identity.memberships"), await CountAsync("org.facilities"),
            await CountAsync("org.work_orders"));

        Admin = await PassTheEndAsync();

        var ended = await Admin.ReadAsync("entitlement");
        Assert.Equal("Ended", TextOf(ended, "state"));
        Assert.Equal(Contact, TextOf(ended.GetProperty("administration"), "contactUrl"));
        Assert.Equal("Pump leaks", TextOf(await Admin.ReadAsync($"work-orders/{work}"), "title"));
        Assert.Equal((people, sites, orders), (await CountAsync("identity.memberships"),
            await CountAsync("org.facilities"), await CountAsync("org.work_orders")));

        // Without another setting people work on, and a second start gives no second trial.
        Assert.True(ended.GetProperty("canWrite").GetBoolean());
        await CreateWorkAsync();
        Assert.Equal("Ended", TextOf(await StartAsync(), "state"));
    }

    [Fact]
    public async Task OnlyATrialCanGoOnWithoutLimits()
    {
        Assert.Equal(MigratorCli.Failure, await ContinueAsync("no-such-organization"));
        Assert.Equal(MigratorCli.Failure, await ContinueAsync(Organization.Slug));
        await StartAsync();

        Assert.Equal(MigratorCli.Success, await ContinueAsync(Organization.Slug));

        Assert.Equal("Continued", TextOf(await Admin.ReadAsync("entitlement"), "state"));
        Assert.Equal(
            (HttpStatusCode.Conflict, "trial.not_running"), (await Admin.PostAsync("samples", new { })).Refusal);
    }
}

/// <summary>The settings of an installation that says nothing about trials.</summary>
public sealed class TrialOffTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    [Fact]
    public async Task WithoutTheSettingNothingIsOffered()
    {
        var entitlement = await Admin.ReadAsync("entitlement");

        Assert.Equal("NotOffered", TextOf(entitlement, "state"));
        Assert.True(entitlement.GetProperty("canWrite").GetBoolean());
        Assert.False(entitlement.GetProperty("administration").GetProperty("canStart").GetBoolean());
        Assert.Equal(
            (HttpStatusCode.ServiceUnavailable, "trial.unavailable"),
            (await Admin.PostAsync("trials", new { })).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "trial.not_running"), (await Admin.PostAsync("samples", new { })).Refusal);
        Assert.Equal(0, (await Admin.DeleteAsync("samples")).Body.GetProperty("removed").GetInt32());
    }
}

/// <summary>The operator chose that people only read after the end.</summary>
public sealed class TrialReadOnlyTests(DatabaseFixture database) : TrialTestBase(database)
{
    private static readonly (HttpStatusCode, string) Ended = (HttpStatusCode.Forbidden, "trial.ended");

    /// <summary>Whoever opens another step after the end names it here, too.</summary>
    private static readonly string[] OpenSteps =
    [
        "ApprovePersonalDataRequest", "CancelVendorJob", "ClearVendorContact", "CreateSavedFilter", "DeactivateMember",
        "DeactivateVendor", "DeleteFile", "DeleteSavedFilter", "DeleteVisitor", "DisableAuthProvider",
        "EndAuthProviderSessions",
        "EndVendorAccess", "EndVendorContract", "HandOverAdministration", "MarkAllNotificationsRead",
        "MarkConversationRead", "MarkNotificationRead", "MuteConversation", "PauseSharing", "ReadTranslations",
        "RejectJoinRequest", "RejectLinkRequest", "RejectPersonalDataRequest", "RemoveAuthProviderDomain",
        "RemoveAuthProviderIdentity", "RemoveSamples", "RevokeConnector", "RevokeGuestLink", "RevokeInvitation",
        "RevokeJoinLink", "RevokeLabel", "RevokeResultLink",
        "SetMemberRoleProfiles", "SetMemberRoles", "SetWorkTypeGrants", "StartTrial", "StopSharing",
        "StopSharingWithVendor", "StopWorkOrderRecurrence", "SuspendMaintenancePlan", "UpdateMailPreferences",
        "UpdateMessagePreference",
        "UpdateNotificationPreferences", "UpdateSavedFilter", "UpdateUserPreferences", "WithdrawSharingPolicy",
        "WithdrawVendorDocument",
    ];

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings) { ["Trial:AtEnd"] = "ReadOnly" };

    [Fact]
    public async Task WithReadOnlyNothingChangesUntilTheOperatorLetsItGoOn()
    {
        var work = await CreateWorkAsync();
        await AddSamplesAsync();
        Admin = await PassTheEndAsync();

        Assert.False((await Admin.ReadAsync("entitlement")).GetProperty("canWrite").GetBoolean());
        Assert.Equal("Pump leaks", TextOf(await Admin.ReadAsync($"work-orders/{work}"), "title"));
        Assert.Equal(Ended, (await CommentAsync(Admin, work)).Refusal);
        Assert.Equal(Ended, (await Admin.PostAsync(
            "locations", new { kind = "Facility", code = "N", name = "N", timeZone = "UTC" })).Refusal);
        Assert.Equal(Ended, (await Admin.PostAsync("samples", new { })).Refusal);

        // Whoever may still read the work may also ask for it in another language.
        var read = await Admin.PostAsync("translations/read", new { items = new[] { new { kind = "Work", id = work } } });
        Assert.Equal(HttpStatusCode.OK, read.Status);
        Assert.Equal("Pump leaks", TextOf(Assert.Single(read.Body.EnumerateArray()).GetProperty("original"), "title"));

        // Steps that take nothing from anybody stay open.
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync("notification-preferences", new
        {
            comments = true,
            mentions = true,
            overdue = true,
            status = true,
            email = false,
        })).Status);
        Assert.Empty((await Admin.DeleteAsync("samples")).Body.GetProperty("kept").EnumerateArray());

        Assert.Equal(MigratorCli.Success, await ContinueAsync(Organization.Slug));
        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(Admin, work)).Status);
    }

    /// <summary>The store can still be read, but nothing in it moves, and work holds no parts.</summary>
    [Fact]
    public async Task AfterTheEndNoStockMoves()
    {
        await StartAsync();
        var work = await CreateWorkAsync();
        var part = (await Admin.PostAsync("parts", new { sku = "BLT-8", name = "Bolt", unit = "Piece" }))
            .Body.GetProperty("part").GetProperty("id").GetGuid();
        var store = (await Admin.PostAsync(
            "warehouses", new { facilityId = Organization.FacilityId, code = "MAIN", name = "Main" })).Id;
        var bin = (await Admin.PostAsync($"warehouses/{store}/bins", new { code = "A-1" })).Id;
        var received = await Admin.PostAsync("stock/receive", new { partId = part, binId = bin, quantity = 5 });
        var held = (await Admin.PostAsync(
            "stock/reserve", new { workOrderId = work, partId = part, binId = bin, quantity = 1 })).Id;
        Admin = await PassTheEndAsync();

        Assert.Equal(HttpStatusCode.OK, received.Status);
        foreach (var (address, body) in new (string, object)[]
                 {
                     ("stock/receive", new { partId = part, binId = bin, quantity = 1 }),
                     ("stock/count", new { partId = part, binId = bin, counted = 1, reason = "Counted." }),
                     ("stock/reserve", new { workOrderId = work, partId = part, binId = bin, quantity = 1 }),
                     ("stock/issue", new { reservationId = held, quantity = 1 }),
                     ($"stock/reservations/{held}/release", new { }),
                 })
        {
            Assert.Equal(Ended, (await Admin.PostAsync(address, body)).Refusal);
        }

        var row = (await Admin.ReadAsync("stock")).GetProperty("items")[0];
        Assert.Equal((5m, 1m), (row.GetProperty("onHand").GetDecimal(), row.GetProperty("reserved").GetDecimal()));
    }

    /// <summary>The records do not exist, so an open step answers that it finds none. A closed one is refused earlier.</summary>
    [Fact]
    public async Task EveryStepThatStaysOpenIsNamedHereAndIsNotRefused()
    {
        await StartAsync();
        Admin = await PassTheEndAsync();
        var open = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.Any(item => item.GetType().Name == "AllowedAfterTrial"))
            .ToDictionary(endpoint => endpoint.Metadata.GetRequiredMetadata<IEndpointNameMetadata>().EndpointName);

        Assert.Equal(OpenSteps, open.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, endpoint) in open)
        {
            var answer = await SendAsync(name, endpoint);
            Assert.True(
                answer.Status is not HttpStatusCode.BadRequest && CodeOf(answer) != Ended.Item2,
                $"{name}: {answer.Status} {answer.Body}");
        }
    }

    [Fact]
    public async Task AfterTheEndRoundsOfCleaningCanOnlyBeRead()
    {
        await StartAsync();
        Admin = await PassTheEndAsync();
        var steps = Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.Contains("/cleaning/", StringComparison.Ordinal)
                && !endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods.Contains("GET"))
            .ToDictionary(endpoint => endpoint.Metadata.GetRequiredMetadata<IEndpointNameMetadata>().EndpointName);

        Assert.Equal(
            [
                "ChangeCleaningProgram", "CheckCleaningRound", "ConfirmCleaningPlace", "CreateCleaningProgram",
                "LeaveOutCleaningPlace", "StartCleaningRound",
            ],
            steps.Keys.Order(StringComparer.Ordinal));
        foreach (var (name, endpoint) in steps)
        {
            Assert.Equal(Ended, (await SendAsync(name, endpoint)).Refusal);
        }

        foreach (var path in new[] { "cleaning/programs", "cleaning/rounds", "reports/cleaning" })
        {
            Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync(path)).Status);
        }
    }

    [Fact]
    public async Task AfterTheEndARoleCanGoButNotCome()
    {
        var person = await SignInAsync("person", Role.Technician);
        await Organization.GrantAsync(person.Member, Organization.FacilityId, Role.Requester);
        await StartAsync();
        Admin = await PassTheEndAsync();

        Assert.Equal(Ended, (await SetRolesAsync(person.Member, Role.Technician, Role.Requester, Role.Planner)).Refusal);
        Assert.Equal(Ended, (await SetRolesAsync(person.Member, Role.Planner)).Refusal);
        Assert.Equal(2, await CountRolesAsync(person.Member));
        Assert.Equal(HttpStatusCode.OK, (await SetRolesAsync(person.Member, Role.Requester)).Status);
        Assert.Equal(1, await CountRolesAsync(person.Member));

        Assert.Equal(MigratorCli.Success, await ContinueAsync(Organization.Slug));
        Assert.Equal(HttpStatusCode.OK, (await SetRolesAsync(person.Member, Role.Requester, Role.Planner)).Status);
    }

    private static string? CodeOf(Answer answer) =>
        answer.Body.ValueKind is JsonValueKind.Object && answer.Body.TryGetProperty("code", out var code)
            ? code.GetString() : null;

    private Task<Answer> SendAsync(string name, RouteEndpoint endpoint)
    {
        var path = endpoint.RoutePattern.RawText!.Split("{orgId:guid}/")[1].TrimEnd('/')
            .Replace("{id:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{memberId:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{checkpoint:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{identityId:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{documentId:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{contractId:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{accessId:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{fileId:guid}", $"{Guid.NewGuid()}", StringComparison.Ordinal)
            .Replace("{domain}", "example.test", StringComparison.Ordinal);
        object body = name switch
        {
            "ApprovePersonalDataRequest" or "RejectPersonalDataRequest" or "SuspendMaintenancePlan"
                or "CancelVendorJob" or "EndVendorContract" =>
                new { version = 1, reason = "The trial is over." },
            "CreateCleaningProgram" => new { facilityId = Organization.FacilityId, terms = Round(), cleaning = Zone() },
            "ChangeCleaningProgram" => new { version = 1, terms = Round(), cleaning = Zone() },
            "CheckCleaningRound" => new { verdict = "Accepted", checkpointIds = Array.Empty<Guid>() },
            "ReadTranslations" => new { items = new[] { new { kind = "Work", id = Guid.NewGuid() } } },
            "CreateSavedFilter" => new { name = "Mine", filter = new { } },
            "UpdateSavedFilter" => new { version = 1, name = "Mine", filter = new { } },
            "UpdateUserPreferences" => new { dateFormat = "Language", weekStart = "Language" },
            "SetMemberRoles" =>
                new { version = 1, grants = new[] { new { role = "Technician", facilityId = Organization.FacilityId } } },
            "UpdateNotificationPreferences" =>
                new { comments = true, mentions = true, overdue = true, status = true, email = false },
            "UpdateMailPreferences" =>
                new { comments = true, mentions = true, overdue = true, status = true, messages = false },
            "UpdateMessagePreference" => new { messages = "Direct" },
            "MarkConversationRead" => new { sequence = 1 },
            "MuteConversation" => new { isMuted = true },
            "SetMemberRoleProfiles" => new { version = 1, grants = Array.Empty<object>() },
            _ => new { version = 1 },
        };
        return Assert.Single(endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods) switch
        {
            // The decision about live positions counts its decisions with a number instead of a version.
            "DELETE" => Admin.DeleteAsync($"{path}?version=1&number=1"),
            "PUT" => Admin.PutAsync(path, body),
            _ => Admin.PostAsync(path, body),
        };
    }

    /// <summary>Complete, so that the end of the trial refuses it and not the check of the entries.</summary>
    private object Round() => new
    {
        name = "Morning round",
        unit = "Day",
        every = 1,
        startsOn = DateOnly.FromDateTime(Api.Clock.GetUtcNow().UtcDateTime).AddDays(1),
        localMinute = 360,
        timeZone = "UTC",
        months = Array.Empty<int>(),
        skippedDays = Array.Empty<DateOnly>(),
        windowMinutes = 60,
        isActive = true,
        checkpoints = new[]
        {
            new { locationId = Guid.NewGuid(), procedureId = Guid.NewGuid(), assigneeId = Guid.NewGuid() },
        },
    };

    private static object Zone() => new
    {
        zoneId = Guid.NewGuid(),
        shift = "Early",
        products = Array.Empty<string>(),
        equipment = Array.Empty<string>(),
    };

    private async Task<Answer> SetRolesAsync(Guid member, params Role[] roles)
    {
        var version = (int)(await Organization.ExecuteAsync(
            "SELECT version FROM identity.memberships WHERE id = $1", member))!;
        var grants = roles.Select(role => new { role = role.ToString(), facilityId = Organization.FacilityId });
        return await Admin.PutAsync($"members/{member}/roles", new { version, grants });
    }

    private Task<long> CountRolesAsync(Guid member) =>
        CountAsync("identity.role_assignments", $"membership_id = '{member}'");
}
