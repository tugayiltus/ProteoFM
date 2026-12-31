using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.LocationSharing;

namespace ProteoFM.IntegrationTests;

/// <summary>The worker, which saves the ends and takes away what the organization does not keep any more.</summary>
[Collection(nameof(RunsAlone))]
public sealed class SharingSweepTests(DatabaseFixture database) : LocationSharingTestBase(database)
{
    private static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(90);

    [Fact]
    public async Task ATrackGoesAfterItsRetention()
    {
        await PublishAsync(retentionHours: 1);
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        await StoreAsync(ada.Client);

        await SweepAsync();
        Assert.Equal(2L, await CountAsync("sharing_points"));

        Api.Clock.Advance(TimeSpan.FromMinutes(31));
        await SweepAsync();
        Assert.Equal(1L, await CountAsync("sharing_points"));

        Api.Clock.Advance(TimeSpan.FromMinutes(30));
        await SweepAsync();
        Assert.Equal(0L, await CountAsync("sharing_points"));

        // That the person has shared stays longer than where.
        Assert.Equal(1L, await CountAsync("sharing_sessions"));
    }

    [Fact]
    public async Task ASessionGoesWithItsLooksAfterItsOwnTime()
    {
        await PublishAsync();
        await SharingPersonAsync();
        await Admin.ReadAsync($"dispatch/live?facilityId={Organization.FacilityId}");
        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await SweepAsync();
        Assert.Equal((1L, 1L), (await CountAsync("sharing_sessions"), await CountAsync("sharing_looks")));

        Api.Clock.Advance(SessionLifetime);
        await SweepAsync();

        Assert.Equal((0L, 0L), (await CountAsync("sharing_sessions"), await CountAsync("sharing_looks")));
    }

    [Fact]
    public async Task TheEndOfTheShiftIsSaved()
    {
        await PublishAsync();
        await SharingPersonAsync();
        await SweepAsync();
        Assert.Null(await EndAsync());

        Api.Clock.Advance(TimeSpan.FromMinutes(61));
        await SweepAsync();

        Assert.Equal("ShiftOver", await EndAsync());
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.sharing_sessions WHERE tenant_id = $1 AND ended_at = ends_at "
            + "AND keep_until = ended_at + interval '90 days'", Organization.Id));
    }

    [Fact]
    public async Task ALostMembershipIsSaved()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Requester' WHERE membership_id = $1", ada.Member);

        await SweepAsync();

        Assert.Equal("MembershipEnded", await EndAsync());
    }

    [Fact]
    public async Task ASignInThatIsGoneIsSaved()
    {
        await PublishAsync();
        await SharingPersonAsync();
        await Organization.ExecuteAsync(
            "DELETE FROM identity.sessions s USING org.sharing_sessions shared "
            + "WHERE s.id = shared.sign_in_id AND shared.tenant_id = $1", Organization.Id);

        await SweepAsync();

        Assert.Equal("SignedOut", await EndAsync());
    }

    [Fact]
    public async Task TheFirstEndStays()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await TellAsync(ada.Client, "stop");
        Api.Clock.Advance(TimeSpan.FromMinutes(61));

        await SweepAsync();

        Assert.Equal("Stopped", await EndAsync());
    }

    /// <summary>The worker cleans up without the right to read where somebody was.</summary>
    [Fact]
    public async Task TheWorkerReadsNoPosition()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);

        Assert.Equal(false, await Organization.ExecuteAsync(
            "SELECT has_column_privilege('proteofm_worker', 'org.sharing_points', 'latitude', 'SELECT') "
            + "OR has_column_privilege('proteofm_worker', 'org.sharing_points', 'longitude', 'SELECT')"));
    }

    [Fact]
    public async Task ThePersonSeesTheSavedEnd()
    {
        await PublishAsync();
        var ada = await SharingPersonAsync();
        await StoreAsync(ada.Client);
        Api.Clock.Advance(TimeSpan.FromMinutes(61));

        await SweepAsync();

        Assert.Equal(JsonValueKind.Null, (await ada.Client.ReadAsync(Own)).GetProperty("session").ValueKind);
        var past = Assert.Single(ItemsOf(await ada.Client.ReadAsync($"{Own}/sessions")));
        Assert.Equal(("ShiftOver", 1), (TextOf(past, "endReason"), past.GetProperty("pointCount").GetInt32()));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(ada.Client)).Status);
    }

    private async Task<string?> EndAsync() => await Organization.ExecuteAsync(
        "SELECT end_reason FROM org.sharing_sessions WHERE tenant_id = $1", Organization.Id) as string;

    /// <summary>Goes through every organization, so the test looks only at its own rows.</summary>
    private async Task SweepAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(
                new ConfigurationBuilder().AddInMemoryCollection(Database.WorkerSettings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddDueSweep()
            .BuildServiceProvider(validateScopes: true);
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<SharingSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("cleaned up", StringComparison.Ordinal));
    }
}
