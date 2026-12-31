using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Reliability;
using Xunit;

namespace ProteoFM.IntegrationTests;

/// <summary>Proposals of other intervals. Only the decision of a person changes a plan.</summary>
public sealed class IntervalProposalTests(DatabaseFixture database) : DowntimeTestBase(database)
{
    private const string Proposals = "interval-proposals";
    private const int Every = 60;
    private const int DaysOfPeriod = 200;

    private static readonly (HttpStatusCode, string) TooLittle =
        (HttpStatusCode.Conflict, "interval_proposal.insufficient_data");

    private static readonly (HttpStatusCode, string) Decided =
        (HttpStatusCode.Conflict, "interval_proposal.decided");

    private static readonly (HttpStatusCode, string) Stale = (HttpStatusCode.Conflict, "version.conflict");

    [Fact]
    public async Task AProposalShowsBothPlansWithTheirGroundsAndChangesNothing()
    {
        var plan = await FailingPlanAsync();
        var work = await AddRepairAsync();
        await CostAsync(work, 200, "TRY");
        await CostAsync(work, 20, "EUR");
        var before = (await ReadPlanAsync(plan)).GetRawText();

        var created = await ProposeAsync(plan);

        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        var proposal = created.Body;
        Assert.Equal("Open", proposal.GetProperty("state").GetString());
        Assert.Equal(IntervalMethod.Name, proposal.GetProperty("method").GetString());
        Assert.Equal(8, proposal.GetProperty("failures").GetInt32());
        Assert.Equal("Medium", proposal.GetProperty("confidence").GetString());
        Assert.Equal((60, 274, 876), SideOf(proposal, "present"));
        Assert.Equal((30, 548, 438), SideOf(proposal, "proposed"));
        Assert.Equal([("EUR", 36.5m, 18.25m), ("TRY", 365m, 182.5m)], CostsOf(proposal));
        Assert.DoesNotContain("robabilit", proposal.ToString(), StringComparison.Ordinal);
        Assert.Equal(before, (await ReadPlanAsync(plan)).GetRawText());
        Assert.Equal(
            (HttpStatusCode.Conflict, "interval_proposal.already_open"), (await ProposeAsync(plan)).Refusal);
        Assert.Single(ItemsOf(await Planner.ReadAsync($"{Proposals}?assetId={Pump}&planId={plan}&state=Open")));
        Assert.Empty(ItemsOf(await Planner.ReadAsync($"{Proposals}?state=Rejected")));
    }

    [Fact]
    public async Task AnAcceptedProposalChangesThePlanWithTheReasonInItsHistory()
    {
        var plan = await FailingPlanAsync();
        var proposal = await ProposeAsync(plan);

        var accepted = await DecideAsync(proposal, "accept", "The bearing fails too often.");

        Assert.True(accepted.Status == HttpStatusCode.OK, $"{accepted.Status} {accepted.Body}");
        Assert.Equal("Accepted", accepted.Body.GetProperty("state").GetString());
        Assert.Equal("The bearing fails too often.", accepted.Body.GetProperty("decisionReason").GetString());
        Assert.NotEqual(JsonValueKind.Null, accepted.Body.GetProperty("decidedBy").ValueKind);
        var changed = await ReadPlanAsync(plan);
        Assert.Equal(30, EveryOf(changed));
        Assert.Equal(2, changed.GetProperty("revisions").GetArrayLength());
        Assert.Contains("The bearing fails too often.", changed.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(Decided, (await DecideAsync(accepted, "accept")).Refusal);
        Assert.Equal(Decided, (await DecideAsync(accepted, "reject")).Refusal);
    }

    [Fact]
    public async Task ARejectionIsKeptWithItsReasonAndChangesNothing()
    {
        var plan = await FailingPlanAsync();
        var proposal = await ProposeAsync(plan);
        var before = (await ReadPlanAsync(plan)).GetRawText();
        Assert.Equal(["reason"], (await DecideAsync(proposal, "reject", " ")).Fields);

        var rejected = await DecideAsync(proposal, "reject", "The pump is replaced soon.");

        Assert.Equal(HttpStatusCode.OK, rejected.Status);
        Assert.Equal(before, (await ReadPlanAsync(plan)).GetRawText());
        var kept = await Planner.ReadAsync($"{Proposals}/{proposal.Id}");
        Assert.Equal("Rejected", kept.GetProperty("state").GetString());
        Assert.Equal("The pump is replaced soon.", kept.GetProperty("decisionReason").GetString());
        Assert.Equal(HttpStatusCode.Created, (await ProposeAsync(plan)).Status);
        Assert.Equal(2, ItemsOf(await Planner.ReadAsync($"{Proposals}?planId={plan}")).Count);
    }

    [Fact]
    public async Task TwoAcceptancesAtOnceChangeThePlanOnce()
    {
        var plan = await FailingPlanAsync();
        var proposal = await ProposeAsync(plan);

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => DecideAsync(proposal, "accept")));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.All(
            answers.Where(answer => answer.Status != HttpStatusCode.OK),
            answer => Assert.Equal(HttpStatusCode.Conflict, answer.Status));
        Assert.Equal(2, (await ReadPlanAsync(plan)).GetProperty("revisions").GetArrayLength());
    }

    [Fact]
    public async Task APlanThatChangedAfterTheProposalIsNotOverwritten()
    {
        var plan = await FailingPlanAsync();
        var proposal = await ProposeAsync(plan);
        var terms = Daily() with { Every = 45 };
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(plan, terms)).Status);

        Assert.Equal(Stale, (await DecideAsync(proposal, "accept")).Refusal);

        Assert.Equal(Every, EveryOf(await ReadPlanAsync(plan)));
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(proposal, "reject")).Status);

        // The new proposal rests on the plan with its draft. The draft of the colleague is not published by the way.
        var second = await ProposeAsync(plan);
        Assert.Equal(WrongState, (await DecideAsync(second, "accept")).Refusal);
        Assert.Equal("Open", (await Planner.ReadAsync($"{Proposals}/{second.Id}")).GetProperty("state").GetString());
    }

    [Fact]
    public async Task WithTooLittleDataThereIsNoProposal()
    {
        var plan = await PlanAsync(Daily() with { Every = Every });
        await FailAsync(5, 10);
        Assert.Equal(TooLittle, (await ProposeAsync(plan)).Refusal);

        var quiet = await AddAssetAsync("P-QUIET");
        var other = await PlanAsync(Daily() with { Every = Every, AssigneeId = null, TeamId = await AddTeamAsync() }, quiet);
        await GoToAsync(Now.AddDays(DaysOfPeriod));
        Assert.Equal(TooLittle, (await ProposeAsync(other)).Refusal);
        Assert.Equal(TooLittle, (await ProposeAsync(await DraftAsync(Daily(), quiet))).Refusal);
        Assert.Empty(ItemsOf(await Planner.ReadAsync(Proposals)));
    }

    [Fact]
    public async Task APersonWithoutTheRightDecidesNothing()
    {
        var plan = await FailingPlanAsync();
        var proposal = await ProposeAsync(plan);
        var site = (await Admin.PostAsync(
            "locations", new { kind = "Facility", code = "FAR", name = "Far", timeZone = "UTC" })).Id;
        var person = await SignInAsync("far-planner", Role.Requester);
        await Organization.GrantAsync(person.Member, site, Role.Planner);

        Assert.Equal(NotAllowed, (await Technician.PostAsync(Proposals, new { planId = plan })).Refusal);
        Assert.Equal(NotAllowed, (await Technician.GetAsync(Proposals)).Refusal);
        Assert.Equal(NotAllowed, (await DecideAsync(proposal, "accept", person: Technician)).Refusal);
        Assert.Equal(NotAllowed, (await DecideAsync(proposal, "reject", person: Technician)).Refusal);
        Assert.Empty(ItemsOf(await person.Client.ReadAsync(Proposals)));
        Assert.Equal(NoSuchRecord, (await person.Client.PostAsync(Proposals, new { planId = plan })).Refusal);
        Assert.Equal(NoSuchRecord, (await DecideAsync(proposal, "accept", person: person.Client)).Refusal);
        Assert.Equal(NoSuchRecord, (await DecideAsync(proposal, "reject", person: person.Client)).Refusal);
        Assert.Equal(Every, EveryOf(await ReadPlanAsync(plan)));
    }

    [Fact]
    public async Task ALimitByTypeHidesTheCostOfHiddenWork()
    {
        var plan = await FailingPlanAsync();
        await CostAsync(await AddRepairAsync(), 200, "TRY");
        var other = await AddRepairAsync();
        var person = await SignInAsync("limited", Role.Planner);
        await CostAsync(other, 100, "TRY");
        var proposal = await ProposeAsync(plan);
        Assert.Equal([("TRY", 547.5m, 273.75m)], CostsOf(proposal.Body));
        await Organization.ExecuteAsync(
            "UPDATE org.work_orders SET work_type_id = $1 WHERE id = $2", WorkType, other);

        await LimitToAsync(person.Member, (string)(await Organization.ExecuteAsync(
            "SELECT key FROM org.work_types WHERE id = $1", WorkType))!);
        var seen = await person.Client.ReadAsync($"{Proposals}/{proposal.Id}");

        Assert.Equal([("TRY", 182.5m, 91.25m)], CostsOf(seen));
        Assert.False(seen.GetProperty("isWithoutLabour").GetBoolean());
        Assert.Equal([("TRY", 547.5m, 273.75m)], CostsOf(await Planner.ReadAsync($"{Proposals}/{proposal.Id}")));
    }

    /// <summary>With the list of time, a sum with labour would tell what a colleague earns.</summary>
    [Fact]
    public async Task LabourIsOnlyInTheCostsOfAPersonWhoMayManageThem()
    {
        var plan = await FailingPlanAsync();
        var rate = await Admin.PostAsync("cost-rates", new
        {
            hourlyRate = 100,
            currency = "TRY",
            startsOn = "2020-01-01",
            facilityId = (Guid?)Organization.FacilityId,
        });
        Assert.True(rate.Status == HttpStatusCode.Created, $"{rate.Status} {rate.Body}");
        var work = await AddWorkOnAsync(Pump, Member);
        await ActAsync(Technician, work, "start");
        var time = await Technician.PostAsync(
            $"work-orders/{work}/time-entries",
            new { startedAt = Now.AddHours(-1), endedAt = Now, note = "Changed it." });
        Assert.True(time.Status == HttpStatusCode.Created, $"{time.Status} {time.Body}");
        await MakeRepairAsync(work);
        await CostAsync(work, 200, "TRY");
        var reader = await SignInAsync("reader", Role.Planner);

        // The person who may not see labour makes the proposal, and the other one still finds it.
        var proposal = await ProposeAsync(plan, reader.Client);
        var all = await Admin.ReadAsync($"{Proposals}/{proposal.Id}");
        var listed = (await reader.Client.ReadAsync(Proposals)).GetProperty("items")[0];

        Assert.Equal([("TRY", 365m, 182.5m)], CostsOf(proposal.Body));
        Assert.True(proposal.Body.GetProperty("isWithoutLabour").GetBoolean());
        Assert.Equal([("TRY", 365m, 182.5m)], CostsOf(listed));
        Assert.True(listed.GetProperty("isWithoutLabour").GetBoolean());
        Assert.Equal([("TRY", 547.5m, 273.75m)], CostsOf(all));
        Assert.False(all.GetProperty("isWithoutLabour").GetBoolean());
    }

    /// <summary>A repair stays at its site when the asset moves, and so does its cost.</summary>
    [Fact]
    public async Task ACostOfAnotherSiteIsOnlyForWhoeverSeesCostsThere()
    {
        var plan = await FailingPlanAsync();
        var north = await Admin.AddFacilityAsync("NORTH");
        await Organization.ExecuteAsync("UPDATE org.assets SET facility_id = $1 WHERE id = $2", north, Pump);
        var there = await AddRepairAsync(north);
        await Organization.ExecuteAsync(
            "UPDATE org.assets SET facility_id = $1 WHERE id = $2", Organization.FacilityId, Pump);
        await CostAsync(there, 100, "TRY", north);
        await CostAsync(await AddRepairAsync(), 200, "TRY");
        var person = await SignInAsync("here", Role.Requester);
        await Organization.GrantAsync(person.Member, Organization.FacilityId, Role.Planner);

        var proposal = await ProposeAsync(plan);
        var seen = await person.Client.ReadAsync($"{Proposals}/{proposal.Id}");

        Assert.Equal([("TRY", 547.5m, 273.75m)], CostsOf(proposal.Body));
        Assert.Equal([("TRY", 365m, 182.5m)], CostsOf(seen));
    }

    [Fact]
    public async Task ALaterCostIsNotInTheProposal()
    {
        var plan = await FailingPlanAsync();
        var work = await AddRepairAsync();
        await CostAsync(work, 200, "TRY");
        var proposal = await ProposeAsync(plan);

        await GoToAsync(Now.AddDays(2));
        await CostAsync(work, 100, "TRY");

        Assert.Equal([("TRY", 365m, 182.5m)], CostsOf(await Planner.ReadAsync($"{Proposals}/{proposal.Id}")));
    }

    private static (int Every, int Work, int Downtime) SideOf(JsonElement proposal, string side)
    {
        var values = proposal.GetProperty(side);
        return (values.GetProperty("every").GetInt32(), values.GetProperty("workMinutes").GetInt32(),
            values.GetProperty("downtimeMinutes").GetInt32());
    }

    private static IEnumerable<(string?, decimal, decimal)> CostsOf(JsonElement proposal) =>
        proposal.GetProperty("costs").EnumerateArray().Select(row => (
            row.GetProperty("currency").GetString(), row.GetProperty("present").GetDecimal(),
            row.GetProperty("proposed").GetDecimal()));

    private static int EveryOf(JsonElement plan) =>
        plan.GetProperty("current").GetProperty("terms").GetProperty("every").GetInt32();

    /// <summary>A plan that ran for 200 days while its asset failed eight times, each time for an hour.</summary>
    private async Task<Guid> FailingPlanAsync()
    {
        var plan = await PlanAsync(Daily() with { Every = Every });
        await GoToAsync(Now.AddDays(DaysOfPeriod));
        await FailAsync(8, 20);
        return plan;
    }

    private async Task FailAsync(int count, int days)
    {
        for (var number = 1; number <= count; number++)
        {
            var start = Now.AddDays(-number * days);
            await RecordAsync(Stop(start, start.AddHours(1)));
        }
    }

    private async Task<Guid> AddTeamAsync() =>
        (await Admin.PostAsync("teams", new { facilityId = Organization.FacilityId, name = "Night" })).Id;

    private async Task<Guid> AddRepairAsync(Guid? facility = null)
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = facility ?? Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assetId = Pump,
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        await MakeRepairAsync(created.Id);
        return created.Id;
    }

    private Task<object?> MakeRepairAsync(Guid work) => Organization.ExecuteAsync(
        """
        UPDATE org.work_orders
        SET work_type_id = (SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective') WHERE id = $2
        """, Organization.Id, work);

    private async Task CostAsync(Guid work, decimal amount, string currency, Guid? facility = null)
    {
        var created = await Admin.PostAsync("costs", new
        {
            facilityId = facility ?? Organization.FacilityId,
            kind = "Other",
            costOn = Text(Today),
            amount,
            currency,
            description = "New bearing.",
            workOrderId = work,
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
    }

    private Task<Answer> ProposeAsync(Guid plan, OrganizationClient? person = null) =>
        (person ?? Planner).PostAsync(Proposals, new { planId = plan });

    private Task<Answer> DecideAsync(
        Answer proposal, string step, string reason = "It fits.", OrganizationClient? person = null) =>
        (person ?? Planner).PostAsync($"{Proposals}/{proposal.Id}/{step}", new { version = proposal.Version, reason });
}
