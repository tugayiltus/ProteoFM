using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Samples in an organization that promises times. Runs alone, because the sweep takes every organization.</summary>
[Collection(nameof(RunsAlone))]
public sealed class SampleServiceLevelTests(DatabaseFixture database) : SlaTestBase(database)
{
    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?> { ["Trial:Enabled"] = "true" };

    [Fact]
    public async Task ASampleStartsNoPeriodAndRealWorkStillDoes()
    {
        await PublishAsync();

        await AddSamplesAsync();
        Assert.Equal(0L, await CountAsync("org.sla_periods"));

        await CreateAsync();
        Assert.Equal(1L, await CountAsync("org.sla_periods"));
    }

    [Fact]
    public async Task AnOldPeriodOfASampleDoesNotEscalateAndGoesWithTheSample()
    {
        await PublishAsync();
        var real = await CreateAsync();
        var sample = await AddSamplesAsync();
        await CopyPeriodAsync(real, sample);

        await SweepAsync();

        Assert.Equal(0L, await CountAsync("org.escalations"));
        Assert.Equal(0L, await CountAsync("org.sla_periods", "next_escalation_at IS NOT NULL"));
        var removed = await Admin.DeleteAsync("samples");
        Assert.Empty(removed.Body.GetProperty("kept").EnumerateArray());
        Assert.Equal(1L, await CountAsync("org.sla_periods"));
    }

    /// <summary>The worker holds the work and then changes its period. The removal must not hold the period by then.</summary>
    [Fact]
    public async Task TheRemovalTakesTheWorkBeforeItsPeriod()
    {
        await PublishAsync();
        var sample = await AddSamplesAsync();
        await CopyPeriodAsync(await CreateAsync(), sample);
        await using var worker = await HeldOrganization.HoldRecordAsync(
            Database, Organization, "SELECT 1 FROM org.work_orders WHERE id = $1 FOR UPDATE", sample);

        var removal = Admin.DeleteAsync("samples");
        await worker.ChangeWhenBlockedAsync(
            "SELECT 1 FROM org.sla_periods WHERE work_order_id = $1 FOR UPDATE NOWAIT", sample);

        Assert.Empty((await removal).Body.GetProperty("kept").EnumerateArray());
    }

    /// <returns>One piece of sample work.</returns>
    private async Task<Guid> AddSamplesAsync()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
        return (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_orders WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id DESC LIMIT 1",
            Organization.Id))!;
    }

    /// <summary>Gives the sample a period of its own with a level whose time has come.</summary>
    private async Task CopyPeriodAsync(Guid real, Guid sample) => await Organization.ExecuteAsync(
        """
        INSERT INTO org.sla_periods
        SELECT (jsonb_populate_record(period, jsonb_build_object(
            'id', gen_random_uuid(), 'work_order_id', $2::uuid, 'next_escalation_at', '2000-01-01T00:00:00Z',
            'escalation_levels', '[{"percent": 50, "recipients": ["Planner"]}]'::jsonb))).*
        FROM org.sla_periods AS period WHERE period.work_order_id = $1
        """,
        real, sample);

    private async Task<long> CountAsync(string table, string condition = "true") => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM {table} WHERE tenant_id = $1 AND {condition}", Organization.Id))!;
}
