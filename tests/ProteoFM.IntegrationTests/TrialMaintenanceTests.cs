using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>Runs alone, because the sweeps take what is due in every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class TrialMaintenanceTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private static readonly (HttpStatusCode, string) Ended = (HttpStatusCode.Forbidden, "trial.ended");

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Trial:Enabled"] = "true",
        ["Trial:Days"] = "30",
        ["Trial:AtEnd"] = "ReadOnly",
    };

    [Fact]
    public async Task ASampleGetsNoMaintenancePlan()
    {
        await StartTrialAsync();
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
        var sample = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.assets WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id LIMIT 1",
            Organization.Id))!;
        var refused = (HttpStatusCode.Conflict, "sample.not_allowed");

        Assert.Equal(
            refused, (await Planner.PostAsync("maintenance-plans", new { assetId = sample, terms = Daily() })).Refusal);

        // No step of a person leads there. The other two steps refuse it all the same.
        var plan = await DraftAsync(Daily());
        await Organization.ExecuteAsync("UPDATE org.maintenance_plans SET asset_id = $2 WHERE id = $1", plan, sample);
        Assert.Equal(refused, (await ChangeAsync(plan, Daily() with { Title = "Change the oil" })).Refusal);
        Assert.Equal(refused, (await StepAsync(plan, "publish")).Refusal);
    }

    [Fact]
    public async Task APlanSaysWhetherItsAssetIsASample()
    {
        await StartTrialAsync();
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
        var plan = await DraftAsync(Daily());
        Assert.False(await IsForSampleAsync(plan));

        await Organization.ExecuteAsync(
            """
            UPDATE org.maintenance_plans SET asset_id =
                (SELECT id FROM org.assets WHERE tenant_id = $2 AND sample_set_id IS NOT NULL ORDER BY id LIMIT 1)
            WHERE id = $1
            """,
            plan, Organization.Id);

        Assert.True(await IsForSampleAsync(plan));
    }

    [Fact]
    public async Task WithoutALimitTheAnswerNamesNoDays()
    {
        var administration = (await Admin.ReadAsync("entitlement")).GetProperty("administration");

        Assert.Equal(JsonValueKind.Null, administration.GetProperty("keepDataDays").ValueKind);
    }

    [Fact]
    public async Task AfterAReadOnlyEndTheWorkerRestsUntilTheOperatorLetsItGoOn()
    {
        var plan = await PlanAsync(Daily());
        var source = await RepeatedWorkAsync();
        await StartTrialAsync();

        await GoToAsync(At(Today.AddDays(31)).AddMinutes(1));
        await SweepBothAsync();
        Assert.Empty(await WorkOfAsync(plan));
        Assert.Equal(0L, await RepeatsOfAsync(source));

        Assert.Equal(MigratorCli.Success, await TrialTestBase.ContinueAsync(Database, Organization.Slug));
        await SweepBothAsync();
        Assert.Single(await WorkOfAsync(plan));
        Assert.Equal(1L, await RepeatsOfAsync(source));
    }

    [Fact]
    public async Task AfterAReadOnlyEndAPlanAndARepetitionCanStillStop()
    {
        var plan = await PlanAsync(Daily());
        var source = await RepeatedWorkAsync();
        await StartTrialAsync();
        await GoToAsync(At(Today.AddDays(31)).AddMinutes(1));

        Assert.Equal(HttpStatusCode.OK, (await StepAsync(plan, "suspend", "The trial is over.")).Status);
        Assert.Equal(Ended, (await StepAsync(plan, "resume")).Refusal);
        var version = (await Planner.ReadAsync($"work-orders/{source}/recurrence")).GetProperty("version").GetInt32();
        Assert.Equal(
            HttpStatusCode.OK, (await Planner.PostAsync($"work-orders/{source}/recurrence/stop", new { version })).Status);
    }

    private async Task<bool> IsForSampleAsync(Guid plan) =>
        (await Admin.ReadAsync($"maintenance-plans/{plan}")).GetProperty("asset").GetProperty("isSample").GetBoolean();

    private async Task StartTrialAsync() =>
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);

    /// <summary>Work that comes again every day.</summary>
    private async Task<Guid> RepeatedWorkAsync()
    {
        var source = await CreateWorkAsync();
        var saved = await Admin.PutAsync(
            $"work-orders/{source}/recurrence",
            new { version = 0, mode = "Calendar", unit = "Day", every = 1, localMinute = Morning });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        return source;
    }

    private async Task SweepBothAsync()
    {
        await SweepAsync();
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<RecurrenceSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be repeated", StringComparison.Ordinal));
    }

    private async Task<long> RepeatsOfAsync(Guid source) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.work_orders WHERE recurs_from_id = $1", source))!;
}
