using System.Net;
using System.Text.Json;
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
}
