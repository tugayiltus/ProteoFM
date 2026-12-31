using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The dispatcher and the visit begin work too, so they ask for the same permit.</summary>
public sealed class WorkPermitFieldTests(DatabaseFixture database, StorageFixture storage)
    : FieldServiceTestBase(database), IClassFixture<StorageFixture>
{
    private PermitOffice office = null!;
    private Person approver = null!;

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        office = new PermitOffice(Organization, Api.Clock);
        approver = await SignInAsync("approver", Role.FacilityAdmin);
        await AddDayShiftAsync(Member);
    }

    [Fact]
    public async Task TheDispatcherDoesNotContinueWithoutAPermit()
    {
        var type = await office.ProtectAsync(Planner, WorkType);
        var call = await TakeCallAsync(Telephone with { Assignee = Member });
        var permit = await office.OpenAsync(Technician, approver.Client, call, type, Member);
        await ActAsync(Technician, call, "start");
        await CallStepAsync(call, "hold", version => new { version, reason = "Access" });
        await office.StepAsync(
            approver.Client, permit, "suspend", version => new { version, note = "The wind is too strong." });

        var refused = await CallStepAsync(call, "continue", version => new { version });

        Assert.Equal(PermitOffice.Needed, refused.Refusal);
        Assert.Equal("OnHold", TextOf(await ReadWorkAsync(call), "status"));
    }

    [Fact]
    public async Task NobodyArrivesWithoutAPermit()
    {
        var type = await office.ProtectAsync(Planner, WorkType);
        var call = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(call, startsAt: At(Today, Eight));

        Assert.Equal(PermitOffice.Needed, (await TryArriveAsync(Technician, visit, PositionNow())).Refusal);
        Assert.Equal(0, await CountAsync("org.visits", "arrived_at IS NOT NULL"));

        await office.OpenAsync(Technician, approver.Client, call, type, Member);
        await ArriveAsync(visit, PositionNow());
        Assert.Equal(1, await CountAsync("org.visits", "arrived_at IS NOT NULL"));
        // The arrival is kept, and the work still waits for its own start.
        Assert.Equal("Assigned", TextOf(await ReadWorkAsync(call), "status"));
    }
}
