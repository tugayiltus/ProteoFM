using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A02 (ADR-0081): who sends costs out, through which connection, and who reads what became of them.</summary>
[Collection(nameof(RunsAlone))]
public sealed class LedgerAccessTests(DatabaseFixture database) : LedgerTestBase(database)
{
    private static readonly string[] OtherScopes = ["ReadDatasets", "ReadCosts", "SendOrders", "SendParts"];

    [Fact]
    public async Task OnlyAConnectionWithTheScopeAtTheSiteGetsCosts()
    {
        var north = await Admin.AddFacilityAsync("NORTH");
        var work = await AddFourLinesAsync();
        var withoutScope = await ConnectAsync("a", OtherScopes);
        var elsewhere = await ConnectAsync("b", BookCosts, north);
        var fitting = await ConnectAsync("c", BookCosts, Organization.FacilityId, north);
        var closed = await ConnectAsync("d");
        await RevokeAsync(closed);

        Assert.Equal(["connectorId"], (await TrySendAsync(withoutScope, work)).Fields);
        Assert.Equal(["connectorId"], (await TrySendAsync(elsewhere, work)).Fields);
        Assert.Equal(Refused("integration.revoked"), (await TrySendAsync(closed, work)).Refusal);

        var head = (await SignInAtAsync("head", north, Role.FacilityAdmin)).Client;
        var offered = await head.ReadAsync($"{Lines}/connections");
        Assert.True(offered.GetProperty("isReady").GetBoolean());
        Assert.Equal(["System b", "System c"], ItemsOf(offered).Select(row => TextOf(row, "name")));
        Assert.All(ItemsOf(offered), row =>
            Assert.Equal(north, Assert.Single(row.GetProperty("facilityIds").EnumerateArray()).GetGuid()));
        Assert.Equal(4, await SendAsync(fitting, work));
    }

    /// <summary>The site was taken from the connection after the line was made, so its price stays here.</summary>
    [Fact]
    public async Task ALineDoesNotLeaveForASiteThatTheConnectionLost()
    {
        var north = await Admin.AddFacilityAsync("NORTH");
        var connector = await ConnectAsync();
        var work = await StartWorkAsync(Machine);
        await AddServiceAsync(work, 900);
        await SendAsync(connector, work);
        await Organization.ExecuteAsync(
            "UPDATE org.connectors SET facility_ids = ARRAY[$2]::uuid[] WHERE id = $1", connector, north);

        await DeliverAsync();

        Assert.Empty(Ledger.Requests);
        Assert.Equal("ConnectionEnded", TextOf(await LineOfAsync(work, "OutsideService"), "problem"));
    }

    [Fact]
    public async Task OnlyWhoManagesTheCostsOfTheSiteSendsThem()
    {
        var north = await Admin.AddFacilityAsync("NORTH");
        var connector = await ConnectAsync();
        var work = await AddFourLinesAsync();
        var planner = (await SignInAsync("planner", Role.Planner)).Client;
        var head = (await SignInAtAsync("head", north, Role.FacilityAdmin)).Client;

        Assert.Equal(Forbidden, (await TrySendAsync(connector, work, planner)).Refusal);
        Assert.Equal(Forbidden, (await TrySendAsync(connector, work, Technician)).Refusal);
        Assert.Equal(["workOrderNumber"], (await TrySendAsync(connector, work, head)).Fields);
        Assert.Equal(Forbidden, (await planner.GetAsync($"{Lines}/connections")).Refusal);
        Assert.Equal(4, await SendAsync(connector, work));

        Assert.Empty(await LinesOfAsync(work, head));
        Assert.NotEmpty(await LinesOfAsync(work, planner));
        Ledger.Refuse = _ => Modules.Integrations.LedgerProblem.Rejected;
        await DeliverAsync();
        var line = await LineOfAsync(work, "Issue");
        Assert.Equal(Forbidden, (await RepeatAsync(planner, line)).Refusal);
        Assert.Equal(NotFound, (await RepeatAsync(head, line)).Refusal);
    }

    /// <summary>A limit by type hides the lines of other work, as it hides their cost.</summary>
    [Fact]
    public async Task ALimitByTypeHidesTheLines()
    {
        var head = await SignInAsync("head", Role.FacilityAdmin);
        var connector = await ConnectAsync();
        var work = await AddFourLinesAsync();
        await SendAsync(connector, work);
        Assert.Equal(4, (await LinesOfAsync(work, head.Client)).Count);

        await LimitAsync(head.Member, "calibration");

        Assert.Empty(await LinesOfAsync(work, head.Client));
        Assert.Equal(["workOrderNumber"], (await TrySendAsync(connector, work, head.Client)).Fields);
    }

    [Fact]
    public async Task AnotherOrganizationSeesAndRepeatsNothing()
    {
        var connector = await ConnectAsync();
        var work = await AddFourLinesAsync();
        Ledger.Refuse = _ => Modules.Integrations.LedgerProblem.Rejected;
        await SendAsync(connector, work);
        await DeliverAsync();
        var line = await LineOfAsync(work, "Issue");
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        Assert.Equal(0, (await stranger.ReadAsync(Lines)).GetProperty("total").GetInt32());
        Assert.Empty(ItemsOf(await stranger.ReadAsync($"{Lines}/connections")));
        Assert.Equal(["workOrderNumber"], (await TrySendAsync(connector, work, stranger)).Fields);
        Assert.Equal(NotFound, (await RepeatAsync(stranger, line)).Refusal);
    }
}

/// <summary>The operator has set no ledger.</summary>
public sealed class LedgerWithoutAdapterTests(DatabaseFixture database) : CostTestBase(database)
{
    private static readonly string[] Scopes = ["BookCosts"];

    [Fact]
    public async Task WithoutALedgerNothingIsSent()
    {
        var work = await StartWorkAsync(Machine);
        var number = await Organization.ExecuteAsync(
            "SELECT year || '-' || lpad(sequence::text, 5, '0') FROM org.work_orders WHERE id = $1", work);
        var connector = (await SucceedAsync(
            Admin.PostAsync("integrations/connectors", new
            {
                name = "Books",
                sourceSystem = "books",
                scopes = Scopes,
                facilityIds = new[] { Organization.FacilityId },
                validDays = 30,
            }),
            HttpStatusCode.Created)).Body.GetProperty("connector").GetProperty("id").GetGuid();

        Assert.False((await Admin.ReadAsync("ledger-lines/connections")).GetProperty("isReady").GetBoolean());
        Assert.Equal(
            Refused("ledger.no_adapter"),
            (await Admin.PostAsync("ledger-lines", new { connectorId = connector, workOrderNumber = number })).Refusal);
    }
}
