using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Security;

namespace ProteoFM.IntegrationTests;

public sealed class VisitorTests(DatabaseFixture database) : SecurityTestBase(database)
{
    private const int DefaultDays = 30;

    [Fact]
    public async Task AVisitorComesAndLeavesOnce()
    {
        var arrived = await ArriveAsync(Guard);
        Assert.True(arrived.Status == HttpStatusCode.Created, $"visitor: {arrived.Status} {arrived.Body}");
        Assert.Single(ItemsOf(await Guard.Client.ReadAsync($"{Visitors}?present=true")));

        var left = await Relief.Client.PostAsync($"{Visitors}/{arrived.Id}/leave", new { });
        var again = await Relief.Client.PostAsync($"{Visitors}/{arrived.Id}/leave", new { });

        Assert.Equal(HttpStatusCode.OK, left.Status);
        Assert.Equal((HttpStatusCode.Conflict, "visitor.left"), again.Refusal);
        Assert.Empty(ItemsOf(await Guard.Client.ReadAsync($"{Visitors}?present=true")));
        Assert.Single(ItemsOf(await Guard.Client.ReadAsync($"{Visitors}?present=false")));
    }

    /// <summary>A new column about a visitor is a decision about personal data and not a side effect.</summary>
    [Fact]
    public async Task OnlyTheNecessaryFieldsAreKept() => Assert.Equal(
        "arrived_at clear_at facility_id host_user_id id left_at name recorded_by tenant_id",
        await Organization.ExecuteAsync(
            "SELECT string_agg(column_name::text, ' ' ORDER BY column_name::text COLLATE \"C\") "
            + "FROM information_schema.columns WHERE table_schema = 'org' AND table_name = 'security_visitors'"));

    [Fact]
    public async Task AVisitorIsDeletedAfterTheRetentionTime()
    {
        await ArriveAsync(Guard);
        Api.Clock.Advance(TimeSpan.FromDays(DefaultDays) - TimeSpan.FromMinutes(1));
        await SweepAsync();
        Assert.Equal(1L, await CountAsync());

        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await SweepAsync();

        Assert.Equal(0L, await CountAsync());
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND details::text LIKE '%Marlen%'",
            Organization.Id));
    }

    [Fact]
    public async Task EarlierDeletionTakesTheRightToHandlePersonalData()
    {
        var visitor = (await ArriveAsync(Guard)).Id;

        Assert.Equal(Forbidden, (await Guard.Client.DeleteAsync($"{Visitors}/{visitor}")).Refusal);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.DeleteAsync($"{Visitors}/{visitor}")).Status);
        Assert.Equal(NotFound, (await Admin.DeleteAsync($"{Visitors}/{visitor}")).Refusal);
        Assert.Equal(0L, await CountAsync());
    }

    [Fact]
    public async Task OnlyTheGateAndTheAdministratorsSeeVisitors()
    {
        var visitor = (await ArriveAsync(Guard)).Id;
        foreach (var role in new[] { Role.Planner, Role.Technician, Role.Requester })
        {
            var person = await SignInAsync($"p{(int)role}", role);
            Assert.Equal(Forbidden, (await person.Client.GetAsync(Visitors)).Refusal);
            Assert.Equal(Forbidden, (await ArriveAsync(person)).Refusal);
        }

        var manager = await SignInAsync("manager", Role.FacilityAdmin);
        Assert.Single(ItemsOf(await manager.Client.ReadAsync(Visitors)));
        var elsewhere = await SignInAsync("elsewhere", Role.Technician);
        await Organization.GrantAsync(elsewhere.Member, await Admin.AddFacilityAsync("OTHER"), Role.SecurityGuard);
        Assert.Empty(ItemsOf(await elsewhere.Client.ReadAsync(Visitors)));
        Assert.Equal(NotFound, (await elsewhere.Client.PostAsync($"{Visitors}/{visitor}/leave", new { })).Refusal);
    }

    [Fact]
    public async Task TheHostBelongsToTheSite()
    {
        var refused = await ArriveAsync(Guard, Guid.NewGuid());

        Assert.Equal(["hostUserId"], refused.Fields);
        Assert.Equal(HttpStatusCode.Created, (await ArriveAsync(Guard, await UserOfAsync(Relief))).Status);
    }

    [Fact]
    public async Task WhoHasOnlyAnOwnRoleReceivesVisitorsAndTakesNoShift()
    {
        var clerk = await SignInAsync("clerk", Role.Requester);
        await GiveOwnRoleAsync(clerk, "Viewer", "ViewLocations");
        await Organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", clerk.Member);
        var user = await UserOfAsync(clerk);

        Assert.Equal(HttpStatusCode.Created, (await ArriveAsync(Guard, user)).Status);
        Assert.Equal(["toUserId"], (await OfferAsync(Guard, clerk)).Fields);
    }

    private async Task<Answer> ArriveAsync(Person person, Guid? host = null) => await person.Client.PostAsync(
        Visitors, new { facilityId = Organization.FacilityId, name = "Marlen Example", hostUserId = host });

    private Task<object?> CountAsync() => Organization.ExecuteAsync(
        "SELECT count(*) FROM org.security_visitors WHERE tenant_id = $1", Organization.Id);

    private async Task SweepAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<VisitorSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be deleted", StringComparison.Ordinal));
    }
}
