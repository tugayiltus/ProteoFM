using System.Net;
using System.Text.Json;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A final measurement outside its limits becomes one finding that goes the ways of every other finding.</summary>
public sealed class MeasurementFindingTests(DatabaseFixture database) : FindingTestBase(database)
{
    private static readonly Guid Inlet = new("00000300-0000-0000-0000-000000000001");
    private static readonly Guid Outlet = new("00000300-0000-0000-0000-000000000002");

    [Fact]
    public async Task ItNamesTheValueTheLimitsAndTheAssetOfTheWork()
    {
        await LimitAsync(Limited(Inlet, "Inlet"));
        var category = (await Admin.PostAsync("asset-categories", new { code = "PMP", name = "Pumps" })).Id;
        var asset = (await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        })).Id;
        var work = await StartedAsync(("assetId", asset));

        await MeasureAsync(work, 6.1m);

        var item = Assert.Single(await AtWorkAsync(Admin, work));
        Assert.Equal(("Inlet", "Medium", "Open"), (TextOf(item, "title"), TextOf(item, "severity"), TextOf(item, "state")));
        Assert.Equal(asset, item.GetProperty("asset").GetProperty("id").GetGuid());
        Assert.Equal(Organization.FacilityId, item.GetProperty("facilityId").GetGuid());
        Assert.Equal(work, item.GetProperty("work").GetProperty("details").GetProperty("workOrderId").GetGuid());
        var finding = await ReadFindingAsync(item.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, finding.GetProperty("description").ValueKind);
        var measured = finding.GetProperty("measurement");
        Assert.Equal(("Pressure", "Bar"), (TextOf(measured, "quantity"), TextOf(measured, "unit")));
        Assert.Equal((1m, 6m, 6.1m), (Number(measured, "least"), Number(measured, "most"), Number(measured, "value")));
        Assert.Equal(JsonValueKind.Null, measured.GetProperty("latest").ValueKind);
    }

    [Fact]
    public async Task WithoutANameTheTitleIsTheValue()
    {
        await LimitAsync(Limited(Inlet, null));
        var work = await StartedAsync();

        await MeasureAsync(work, 6.10m);

        Assert.Equal("6.1 bar", TextOf(Assert.Single(await AtWorkAsync(Admin, work)), "title"));
    }

    [Fact]
    public async Task EveryConditionHasOneFindingAlsoAtTheSameTime()
    {
        await LimitAsync(Limited(Inlet, "Inlet"), Limited(Outlet, "Outlet"));
        var work = await StartedAsync();
        await MeasureAsync(work, 6);
        Assert.Empty(await AtWorkAsync(Admin, work));

        await Task.WhenAll(
            MeasureAsync(work, 9), MeasureAsync(work, 0), MeasureAsync(work, 9, Outlet), MeasureAsync(work, 0, Outlet));

        Assert.Equal(["Inlet", "Outlet"], (await AtWorkAsync(Admin, work)).Select(row => TextOf(row, "title")).Order());
        Assert.Equal(2L, await Organization.ExecuteAsync(
            "SELECT count(DISTINCT finding_id) FROM org.threshold_follow_ups WHERE work_order_id = $1", work));
    }

    [Fact]
    public async Task AValueInsideTheLimitsIsNotedAndClosesNothing()
    {
        await LimitAsync(Limited(Inlet, "Inlet"));
        var work = await StartedAsync();
        await MeasureAsync(work, 9);
        await MeasureAsync(work, 5);

        var id = Assert.Single(await AtWorkAsync(Admin, work)).GetProperty("id").GetGuid();
        var finding = await ReadFindingAsync(id);
        var history = ItemsOf(await Admin.ReadAsync($"{Findings}/{id}/history"));

        Assert.Equal("Open", StateOf(finding));
        var measured = finding.GetProperty("measurement");
        Assert.Equal((9m, 5m), (Number(measured, "value"), Number(measured.GetProperty("latest"), "value")));
        Assert.False(measured.GetProperty("latest").GetProperty("isOutside").GetBoolean());
        Assert.Equal(["finding.measured_inside", "finding.created"], history.Select(row => TextOf(row, "action")));

        await MeasureAsync(work, 0);
        Assert.True((await ReadFindingAsync(id)).GetProperty("measurement").GetProperty("latest").GetProperty("isOutside").GetBoolean());
        Assert.Single(await AtWorkAsync(Admin, work));
    }

    [Fact]
    public async Task WhoeverMeasuredNeverVerifies()
    {
        await Organization.GrantAsync(Planner.Member, Organization.FacilityId, Role.Technician);
        await LimitAsync(Limited(Inlet, "Inlet"));
        var work = await SaveWorkAsync(("assignment", new { assigneeId = Planner.Member }));
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(Planner.Client, work, "start")).Status);
        await MeasureAsync(work, 9, person: Planner.Client);
        var id = Assert.Single(await AtWorkAsync(Admin, work)).GetProperty("id").GetGuid();
        await AssignFindingAsync(id, Technician.Member);
        await CorrectAsync(Technician.Client, id);

        var own = await TryVerifyAsync(Planner.Client, id);

        Assert.Equal((HttpStatusCode.Forbidden, "finding.not_independent"), own.Refusal);
        Assert.False((await Planner.Client.ReadAsync($"{Findings}/{id}")).GetProperty("canVerify").GetBoolean());
        Assert.Equal("Closed", StateOf(await VerifyAsync(Admin, id)));
    }

    [Theory]
    [InlineData("EveryFailure", true)]
    [InlineData("CriticalOnly", false)]
    [InlineData("Never", false)]
    public async Task CorrectiveWorkFollowsTheRuleOfTheOrganization(string automaticWork, bool isMade)
    {
        var rule = await Admin.PutAsync("finding-rule", new { version = 0, automaticWork });
        Assert.True(rule.Status == HttpStatusCode.OK, $"rule: {rule.Status} {rule.Body}");
        await LimitAsync(Limited(Inlet, "Inlet"));
        var work = await StartedAsync();

        await MeasureAsync(work, 9);

        var corrective = Assert.Single(await AtWorkAsync(Admin, work)).GetProperty("correctiveWork");
        Assert.Equal(isMade, corrective.ValueKind != JsonValueKind.Null);
    }

    [Fact]
    public async Task AtSensitiveWorkOnlyItsTeamsSeeIt()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        await LimitAsync(Limited(Inlet, "Inlet"));
        var work = await SensitiveWorkAsync(handler);

        await MeasureAsync(work, 9);

        var id = Assert.Single(await AtWorkAsync(handler.Client, work)).GetProperty("id").GetGuid();
        Assert.Single(await AtWorkAsync(Technician.Client, work));
        foreach (var outsider in new[] { Admin, Planner.Client })
        {
            Assert.Empty(await AtWorkAsync(outsider, work));
            Assert.Equal(HttpStatusCode.NotFound, (await outsider.GetAsync($"{Findings}/{id}")).Status);
        }
    }

    private static decimal Number(JsonElement row, string field) => row.GetProperty(field).GetDecimal();

    private static object Limited(Guid id, string? subject) => new
    {
        id,
        stage = "HandIn",
        kind = "FinalMeasurement",
        subject,
        quantity = "Pressure",
        unit = "Bar",
        least = 1,
        most = 6,
    };

    private static async Task<IReadOnlyList<JsonElement>> AtWorkAsync(OrganizationClient person, Guid work) =>
        ItemsOf(await person.ReadAsync($"{Findings}?workOrderId={work}"));

    /// <summary>Publishes the conditions for the type of work of these tests.</summary>
    private async Task LimitAsync(params object[] conditions)
    {
        var rules = $"work-types/{WorkType}/field-rules";
        var saved = await Admin.PutAsync($"{rules}/draft", new { version = await RulesVersionAsync(rules), conditions });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await Admin.PostAsync($"{rules}/publish", new { version = await RulesVersionAsync(rules) });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
    }

    private async Task<int> RulesVersionAsync(string rules) =>
        (await Admin.ReadAsync(rules)).GetProperty("version").GetInt32();

    private async Task<Guid> StartedAsync(params (string Field, object? Value)[] changes)
    {
        var work = await SaveWorkAsync([.. changes, ("assignment", new { assigneeId = Technician.Member })]);
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(Technician.Client, work, "start")).Status);
        return work;
    }

    private async Task MeasureAsync(
        Guid work, decimal value, Guid? condition = null, OrganizationClient? person = null)
    {
        var measured = await (person ?? Technician.Client).PostAsync(
            $"work-orders/{work}/field-conditions/{condition ?? Inlet}/proof", new { value, unit = "Bar" });
        Assert.True(measured.Status == HttpStatusCode.OK, $"measure: {measured.Status} {measured.Body}");
    }
}
