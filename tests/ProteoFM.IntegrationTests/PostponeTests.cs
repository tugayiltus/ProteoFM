using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweep takes the due work of every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class PostponeTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;
    private OrganizationClient technician = null!;
    private Guid member;
    private Guid workType;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
        workType = (Guid)(await organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", organization.Id))!;
        var email = $"tech@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Technician);
        technician = new OrganizationClient(await api.SignInAsync(organization, email), organization);
        member = await admin.MemberAsync(email);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task WorkComesBackToItsPersonAtTheTime()
    {
        var id = await CreateAsync(member);

        var postponed = await PostponeAsync(admin, id, TimeSpan.FromHours(2));

        Assert.Equal("Postponed", postponed.Body.GetProperty("status").GetString());
        Assert.NotEqual(default, postponed.Body.GetProperty("postponedUntil").GetDateTimeOffset());
        await SweepAsync();
        Assert.Equal("Postponed", (await ReadAsync(id)).GetProperty("status").GetString());

        api.Clock.Advance(TimeSpan.FromHours(2));
        await SweepAsync();

        var back = await ReadAsync(id);
        Assert.Equal("Assigned", back.GetProperty("status").GetString());
        Assert.Equal(member, back.GetProperty("assignee").GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, back.GetProperty("postponedUntil").ValueKind);
        Assert.Equal(3, back.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await technician.PostAsync($"work-orders/{id}/start", new { version = 3 })).Status);
    }

    [Fact]
    public async Task WorkGoesToTheQueueWhenItsPersonIsNoTechnicianAnyMore()
    {
        var id = await CreateAsync(member);
        await PostponeAsync(admin, id, TimeSpan.FromHours(1));
        await organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", member);

        api.Clock.Advance(TimeSpan.FromHours(1));
        await SweepAsync();

        var back = await ReadAsync(id);
        Assert.Equal("Open", back.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, back.GetProperty("assignee").ValueKind);
    }

    [Fact]
    public async Task APastTimeIsRefused()
    {
        var id = await CreateAsync(member);

        foreach (var wait in new[] { TimeSpan.Zero, TimeSpan.FromMinutes(-1) })
        {
            var refused = await PostponeAsync(admin, id, wait);
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
            Assert.Equal(
                "work_order.postpone_past", refused.Body.GetProperty("errors").GetProperty("until")[0].GetString());
        }
    }

    [Fact]
    public async Task WorkInProgressIsNotPostponedAndATechnicianDoesNotPostpone()
    {
        var id = await CreateAsync(member);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await PostponeAsync(technician, id, TimeSpan.FromHours(1))).Refusal);

        await technician.PostAsync($"work-orders/{id}/start", new { version = await VersionAsync(id) });

        Assert.Equal(WrongStatus, (await PostponeAsync(admin, id, TimeSpan.FromHours(1))).Refusal);
    }

    [Fact]
    public async Task PostponedWorkCanBeCancelledAndDoesNotComeBack()
    {
        var id = await CreateAsync(member);
        await PostponeAsync(admin, id, TimeSpan.FromHours(1));

        var cancelled = await admin.PostAsync(
            $"work-orders/{id}/cancel", new { version = await VersionAsync(id), reason = "Not needed." });
        api.Clock.Advance(TimeSpan.FromHours(2));
        await SweepAsync();

        Assert.Equal(HttpStatusCode.OK, cancelled.Status);
        Assert.Equal("Cancelled", (await ReadAsync(id)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task TheHistoryNamesWhoCouldNotKeepThePostponedWork()
    {
        var id = await CreateAsync(member);
        await PostponeAsync(admin, id, TimeSpan.FromHours(1));
        await organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", member);

        api.Clock.Advance(TimeSpan.FromHours(1));
        await SweepAsync();

        Assert.Equal("Open", (await ReadAsync(id)).GetProperty("status").GetString());
        Assert.Equal(member.ToString(), await organization.ExecuteAsync(
            "SELECT details->>'fromId' FROM platform.audit_events WHERE subject_id = $1 "
            + "AND action = 'work_order.postponement_ended'", id));
    }

    [Fact]
    public async Task TwoWorkersBringEachWorkBackOnce()
    {
        var ids = new List<Guid>();
        for (var number = 0; number < 12; number++)
        {
            ids.Add(await CreateAsync(member));
            await PostponeAsync(admin, ids[^1], TimeSpan.FromHours(1));
        }

        api.Clock.Advance(TimeSpan.FromHours(1));
        await Task.WhenAll(SweepAsync(), SweepAsync());
        await SweepAsync();

        foreach (var id in ids)
        {
            Assert.Equal(1L, await organization.ExecuteAsync(
                "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 "
                + "AND action = 'work_order.postponement_ended' AND actor_user_id IS NULL", id));
            Assert.Equal(3, await VersionAsync(id));
        }
    }

    [Fact]
    public async Task TheWorkerSeesOnlyPostponedWorkOfOtherOrganizations()
    {
        await CreateAsync(member);
        await PostponeAsync(admin, await CreateAsync(member), TimeSpan.FromHours(1));
        await using var source = Npgsql.NpgsqlDataSource.Create(database.WorkerConnection);
        await using var command = source.CreateCommand(
            "SELECT count(*) FILTER (WHERE status = 'Postponed'), count(*) FILTER (WHERE status <> 'Postponed') "
            + "FROM org.work_orders");

        await using var reader = await command.ExecuteReaderAsync(Token);

        Assert.True(await reader.ReadAsync(Token));
        Assert.True(reader.GetInt64(0) >= 1);
        Assert.Equal(0, reader.GetInt64(1));
    }

    private async Task SweepAsync()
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
        await worker.GetRequiredService<DueSweep>().RunAsync(Token);
        var failures = logs.Lines.Where(line => line.Contains("could not be handled", StringComparison.Ordinal)).ToList();
        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    private async Task<Answer> PostponeAsync(OrganizationClient person, Guid id, TimeSpan wait) =>
        await person.PostAsync(
            $"work-orders/{id}/postpone",
            new { version = await VersionAsync(id), until = api.Clock.GetUtcNow() + wait });

    private Task<JsonElement> ReadAsync(Guid id) => admin.ReadAsync($"work-orders/{id}");

    private async Task<int> VersionAsync(Guid id) => (int)(await organization.ExecuteAsync(
        "SELECT version FROM org.work_orders WHERE id = $1", id))!;

    private async Task<Guid> CreateAsync(Guid assigneeId)
    {
        var created = await admin.PostAsync("work-orders", new
        {
            facilityId = organization.FacilityId,
            workTypeId = workType,
            priority = "Medium",
            title = "Pump",
            description = "What has to be done.",
            assignment = new { assigneeId },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }
}
