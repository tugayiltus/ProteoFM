using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class SecurityHandoverTests(DatabaseFixture database) : SecurityTestBase(database)
{
    private static readonly (HttpStatusCode, string) Changed = (HttpStatusCode.Conflict, "security.handover_changed");
    private static readonly (HttpStatusCode, string) Open = (HttpStatusCode.Conflict, "security.handover_open");
    private static readonly (HttpStatusCode, string) Over = (HttpStatusCode.Conflict, "security.handover_over");

    [Fact]
    public async Task EachOpenIncidentGoesOverAndIsAccepted()
    {
        var open = IdOf(await RecordAsync());
        var resolved = IdOf(await RecordAsync());
        await ResolveAsync(Guard, resolved);
        var closed = IdOf(await RecordAsync());
        await ResolveAsync(Guard, closed);
        await ReviewAsync(Supervisor, closed, isAccepted: true);
        var offered = await OfferAsync(Guard, Relief, "The gate sticks.");
        Assert.True(offered.Status == HttpStatusCode.Created, $"handover: {offered.Status} {offered.Body}");

        var seen = await Relief.Client.ReadAsync($"{Handovers}/{offered.Id}");
        var named = seen.GetProperty("incidents").EnumerateArray().Select(IdOf).ToList();
        var accepted = await AcceptAsync(Relief, offered.Id, [.. named]);

        Assert.True(seen.GetProperty("canAccept").GetBoolean());
        Assert.Equal(new[] { open, resolved }.Order(), named.Order());
        Assert.Equal((HttpStatusCode.OK, "Accepted"), (accepted.Status, StateOf(accepted.Body)));
        foreach (var id in new[] { open, resolved })
        {
            var incident = await Relief.Client.ReadAsync($"{Incidents}/{id}");
            Assert.Equal("HandedOver", KindsOf(incident)[^1]);
        }

        Assert.Equal(2L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.security_incidents WHERE tenant_id = $1 AND holder_id = $2",
            Organization.Id, await UserOfAsync(Relief)));

        // The closed one stays with the guard who had it, and the record of the handover keeps what went over.
        await ResolveAsync(Relief, open);
        await ReviewAsync(Supervisor, open, isAccepted: true);
        Assert.Equal(2, (await Guard.Client.ReadAsync($"{Handovers}/{offered.Id}")).GetProperty("incidents").GetArrayLength());
    }

    /// <summary>An incident that comes while the handover waits is not lost: the receiver has to look again.</summary>
    [Fact]
    public async Task AnIncidentThatCameMeanwhileIsNotLost()
    {
        var first = IdOf(await RecordAsync());
        var offered = await OfferAsync(Guard, Relief);
        var second = IdOf(await RecordAsync());

        Assert.Equal(Changed, (await AcceptAsync(Relief, offered.Id, first)).Refusal);
        Assert.Equal(Changed, (await AcceptAsync(Relief, offered.Id)).Refusal);
        Assert.Equal("Waiting", StateOf(await Relief.Client.ReadAsync($"{Handovers}/{offered.Id}")));

        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(Relief, offered.Id, first, second)).Status);
    }

    [Fact]
    public async Task RecordingAndAcceptingAtTheSameTimeLosesNothing()
    {
        var offered = await OfferAsync(Guard, Relief);

        var accepting = AcceptAsync(Relief, offered.Id);
        var recording = RecordAsync(Supervisor);
        var accepted = await accepting;
        var incident = IdOf(await recording);

        // Either the receiver has seen it, or it came after the handover and stands in the list of the new shift.
        Assert.True(accepted.Status == HttpStatusCode.OK || accepted.Refusal == Changed, $"{accepted.Status} {accepted.Body}");
        Assert.Equal(incident, IdOf(Assert.Single(ItemsOf(await Relief.Client.ReadAsync(Incidents)))));
    }

    [Fact]
    public async Task OnlyTheReceiverAcceptsAndOnlyOnce()
    {
        var offered = await OfferAsync(Guard, Relief);

        Assert.Equal(Forbidden, (await AcceptAsync(Guard, offered.Id)).Refusal);
        Assert.Equal(Forbidden, (await AcceptAsync(Supervisor, offered.Id)).Refusal);
        Assert.Equal(Open, (await OfferAsync(Supervisor, Relief)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await AcceptAsync(Relief, offered.Id)).Status);
        Assert.Equal(Over, (await AcceptAsync(Relief, offered.Id)).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await OfferAsync(Relief, Guard)).Status);
    }

    [Fact]
    public async Task TheGiverOrTheSupervisorTakesItBack()
    {
        var first = await OfferAsync(Guard, Relief);

        Assert.Equal(Forbidden, (await Relief.Client.PostAsync($"{Handovers}/{first.Id}/withdraw", new { })).Refusal);
        var withdrawn = await Guard.Client.PostAsync($"{Handovers}/{first.Id}/withdraw", new { });
        Assert.Equal("Withdrawn", StateOf(withdrawn.Body));
        Assert.Equal(Over, (await AcceptAsync(Relief, first.Id)).Refusal);
        var second = await OfferAsync(Guard, Relief);
        Assert.Equal(
            HttpStatusCode.OK, (await Supervisor.Client.PostAsync($"{Handovers}/{second.Id}/withdraw", new { })).Status);
    }

    [Fact]
    public async Task TheShiftGoesOnlyToSomebodyWhoHandlesIncidents()
    {
        var technician = await SignInAsync("technician", Role.Technician);

        Assert.Equal(["toUserId"], (await OfferAsync(Guard, technician)).Fields);
        Assert.Equal(["toUserId"], (await OfferAsync(Guard, Guard)).Fields);

        var people = (await Guard.Client.ReadAsync($"security/people?facilityId={Organization.FacilityId}")).EnumerateArray();
        var user = await UserOfAsync(technician);
        Assert.False(people.Single(person => person.GetProperty("userId").GetGuid() == user)
            .GetProperty("handlesIncidents").GetBoolean());
        Assert.Equal(
            Forbidden,
            (await technician.Client.GetAsync($"security/people?facilityId={Organization.FacilityId}")).Refusal);
    }
}
