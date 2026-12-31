using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Work that needs a permit begins and goes on only under a started one. Each way that begins work has its test. The visit
/// and the dispatcher are in <see cref="WorkPermitFieldTests"/>.
/// </summary>
public sealed class WorkPermitGateTests(DatabaseFixture database, StorageFixture storage)
    : WorkPermitTestBase(database, storage)
{
    /// <summary>The report about waiting counts from the stop of the permit until the site is handed back.</summary>
    [Fact]
    public async Task TheWaitForAPermitStandsInTheReport()
    {
        var (_, permit, _) = await RunningAsync();
        Assert.Equal(HttpStatusCode.OK, (await SuspendAsync(permit)).Status);
        Api.Clock.Advance(TimeSpan.FromMinutes(12));
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Technician.Client, permit, "hand-back")).Status);
        Api.Clock.Advance(TimeSpan.FromMinutes(30));

        var report = await Admin.ReportAsync("R09");

        Assert.Equal(0.2m, Math.Round(report.Value!.Value, 2));
        Assert.Equal("Waiting for approval", Assert.Single(report.Rows).GetProperty("kind").GetString());
    }

    [Fact]
    public async Task WorkStartsOnlyUnderAStartedPermit()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        Assert.Equal(["Missing"], await PermitOffice.GapsAsync(Technician.Client, work));
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);

        var permit = await Office.DraftAsync(Technician.Client, work, type, [Technician.Member]);
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);
        await Office.StepAsync(Technician.Client, permit, "submit");
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);
        await Office.ApproveAsync(Approver.Client, permit);
        Assert.Equal(["NotStarted"], await PermitOffice.GapsAsync(Technician.Client, work));
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);
        Assert.Equal(0, await TimersAsync(work));

        await Office.TryStartAsync(Technician.Client, permit);
        Assert.Equal([null], await PermitOffice.GapsAsync(Technician.Client, work));
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        Assert.Equal(1, await TimersAsync(work));
    }

    [Fact]
    public async Task ASuspendedPermitStopsTheWorkAndItsTimer()
    {
        var (work, permit, _) = await RunningAsync();

        await SuspendAsync(permit);

        Assert.Equal("OnHold", await StatusOfAsync(work));
        Assert.Equal(0, await TimersAsync(work));
        Assert.Contains(
            "work_order.permit_stopped",
            (await Admin.ReadAsync($"work-orders/{work}/history")).GetRawText(), StringComparison.Ordinal);
        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);
    }

    [Fact]
    public async Task AWorkWithoutItsPermitIsInTheViewOfPausedWorks()
    {
        var (work, permit, _) = await RunningAsync();
        await SuspendAsync(permit);

        var row = Assert.Single((await Admin.OperationAsync("A13")).Rows);

        Assert.Equal(
            (work.ToString(), "HeldForApproval", "ActionPaused", 0m),
            (row.Key, row.Term("HoldReason"), row.Term("LastAction"), row.Value("PausedMinutes")));

        await Organization.GrantAsync(Technician.Member, Organization.FacilityId, Role.FacilityAdmin);
        Assert.False(await MayResumeAsync());
        var from = Api.Clock.GetUtcNow();
        var renewed = PermitOffice.IdOf((await Technician.Client.PostAsync(
            $"{PermitOffice.Permits}/{permit}/renew",
            new { validFrom = from, validUntil = from + PermitOffice.Period })).Body);
        await Office.StepAsync(Technician.Client, renewed, "submit");
        await Office.ApproveAsync(Approver.Client, renewed);
        Assert.False(await MayResumeAsync());
        await Office.TryStartAsync(Technician.Client, renewed);
        Assert.True(await MayResumeAsync());

        async Task<bool> MayResumeAsync() => Assert.Single(
                (await Technician.Client.OperationAsync("A13")).View.GetProperty("rows").GetProperty("items").EnumerateArray())
            .GetProperty("actions").GetProperty("canResume").GetBoolean();
    }

    [Fact]
    public async Task RestingWorkGoesOnOnlyUnderAPermit()
    {
        var (work, permit, _) = await RunningAsync();
        await ActAsync(Technician.Client, work, "hold", version => new { version, reason = "Parts" });
        await SuspendAsync(permit);

        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);
        Assert.Equal(0, await TimersAsync(work));
    }

    [Fact]
    public async Task OnlyTheCrewWorksUnderThePermit()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var other = await SignInAsync("other", Role.Technician);
        var work = await GivenWorkAsync();
        await OpenAsync(work, type);
        await AssignAsync(work, other.Member);

        Assert.Equal(["NotInCrew"], await PermitOffice.GapsAsync(other.Client, work));
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work, other.Client)).Refusal);
    }

    [Fact]
    public async Task AnInspectionOfTheWorkNeedsThePermitToo()
    {
        var procedure = await PublishedAsync();
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = procedure, number = 1 }),
            ("assignment", new { assigneeId = Technician.Member }));
        var permit = await OpenAsync(work, type);
        await ActAsync(Technician.Client, work, "start");

        // After the hand-back the work is still in progress, so only the permit can refuse.
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Technician.Client, permit, "hand-back")).Status);
        Assert.Equal("InProgress", await StatusOfAsync(work));
        Assert.Equal(
            PermitOffice.Needed, (await Technician.Client.PostAsync(Inspections, new { workOrderId = work })).Refusal);
    }

    [Fact]
    public async Task NoStepOfAnInspectionIsTakenWithoutThePermit()
    {
        var procedure = await PublishedAsync();
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = procedure, number = 1 }),
            ("assignment", new { assigneeId = Technician.Member }));
        var permit = await OpenAsync(work, type);
        await ActAsync(Technician.Client, work, "start");
        var inspection = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Technician.Client, permit, "hand-back")).Status);

        var refused = await AnswerAsync(Technician.Client, inspection, Seal, 0, YesNo(Seal, true));

        Assert.Equal(PermitOffice.Needed, refused.Refusal);
    }

    [Fact]
    public async Task ReturnedWorkWaitsForANewPermit()
    {
        var (work, permit, _) = await RunningAsync();
        Assert.Equal(Conflict("not_handed_back"), (await HandInAsync(work)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Office.SignedAsync(Technician.Client, permit, "hand-back")).Status);
        Assert.Equal(0, await TimersAsync(work));
        Assert.Equal(HttpStatusCode.OK, (await HandInAsync(work)).Status);

        await ActAsync(Admin, work, "return", version => new { version, reason = "It leaks again." });

        Assert.Equal("Assigned", await StatusOfAsync(work));
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);
    }

    [Fact]
    public async Task WorkIsNotCancelledWhileTheCrewAnswersForThePlace()
    {
        var (work, permit, _) = await RunningAsync();
        await SuspendAsync(permit);

        var refused = await Admin.PostAsync(
            $"work-orders/{work}/cancel", new { version = await WorkVersionAsync(work), reason = "Not needed." });

        Assert.Equal(Conflict("not_handed_back"), refused.Refusal);
    }

    /// <summary>The clock decides, also before the worker has ended the permit.</summary>
    [Fact]
    public async Task AnExpiredPermitCountsNoMore()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        await OpenAsync(work, type);
        Api.Clock.Advance(PermitOffice.Period);

        Assert.Equal(["OutsidePeriod"], await PermitOffice.GapsAsync(Technician.Client, work));
        Assert.Equal(PermitOffice.Needed, (await StartAsync(work)).Refusal);
    }

    [Fact]
    public async Task AnotherPlaceNeedsANewApproval()
    {
        var (work, permit, _) = await RunningAsync();
        var asset = await AddPumpAsync();

        Assert.Equal(HttpStatusCode.OK, (await ChangeWorkAsync(Admin, work, WorkType, asset)).Status);

        Assert.Equal("Suspended", await Office.StateAsync(permit));
        Assert.Equal("OnHold", await StatusOfAsync(work));
        Assert.Equal(0, await TimersAsync(work));
        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);
    }

    [Fact]
    public async Task AnotherPlaceEndsAnApprovalThatWasNotUsed()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var permit = await Office.ApproveAsync(Technician.Client, Approver.Client, work, type, [Technician.Member]);

        await ChangeWorkAsync(Admin, work, WorkType, await AddPumpAsync());

        Assert.Equal(Conflict("wrong_state"), (await Office.TryStartAsync(Technician.Client, permit)).Refusal);
    }

    /// <summary>New measures count from the next start. Work that runs is not stopped by them.</summary>
    [Fact]
    public async Task NewMeasuresNeedANewApproval()
    {
        var (work, _, _) = await RunningAsync();
        await Office.PublishAsync(Admin, terms: PermitOffice.Terms("Two people watch the fire."));
        Assert.Equal("InProgress", await StatusOfAsync(work));
        Assert.Equal(["MeasuresChanged"], await PermitOffice.GapsAsync(Technician.Client, work));

        await ActAsync(Technician.Client, work, "hold", version => new { version, reason = "Parts" });

        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);
    }

    [Fact]
    public async Task NewMeasuresRefuseAnApprovalOfTheOldOnes()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var permit = await Office.SubmitAsync(Technician.Client, await GivenWorkAsync(), type, [Technician.Member]);
        await Office.PublishAsync(Admin, terms: PermitOffice.Terms("Two people watch the fire."));

        Assert.Equal(Conflict("outdated"), (await Office.TryStepAsync(Approver.Client, permit, "review")).Refusal);
    }

    /// <summary>A planner adds a need to one work order, and running work rests at once.</summary>
    [Fact]
    public async Task ANewNeedStopsRunningWork()
    {
        var type = await Office.PublishAsync(Admin);
        var work = await GivenWorkAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        var planner = await SignInAsync("planner", Role.Planner);

        Assert.Equal(HttpStatusCode.OK, (await NeedAsync(planner.Client, work, null, type)).Status);

        Assert.Equal("OnHold", await StatusOfAsync(work));
        Assert.Equal(0, await TimersAsync(work));
        Assert.Equal(PermitOffice.Needed, (await TryResumeAsync(work)).Refusal);
    }

    [Fact]
    public async Task WorkOfAnotherKindNeedsNothing()
    {
        await Office.ProtectAsync(Admin, await OtherTypeAsync());
        var work = await GivenWorkAsync();

        Assert.Empty(await PermitOffice.GapsAsync(Technician.Client, work));
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
    }

    private async Task<Guid> AddPumpAsync()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category.Id,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }
}
