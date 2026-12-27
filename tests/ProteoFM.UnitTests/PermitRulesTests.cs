using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.UnitTests;

public sealed class PermitRulesTests
{
    private static readonly Guid Applicant = new("00000500-0000-0000-0000-000000000001");
    private static readonly Guid Worker = new("00000500-0000-0000-0000-000000000002");
    private static readonly Guid Approver = new("00000500-0000-0000-0000-000000000003");

    /// <summary>The steps of a permit under which nobody has worked.</summary>
    [Theory]
    [InlineData(WorkPermitState.Draft, "Edit Submit Withdraw")]
    [InlineData(WorkPermitState.Submitted, "Review Refuse Withdraw")]
    [InlineData(WorkPermitState.Reviewed, "Approve Refuse Withdraw")]
    [InlineData(WorkPermitState.Refused, "")]
    [InlineData(WorkPermitState.Withdrawn, "")]
    [InlineData(WorkPermitState.Approved, "Withdraw Start Suspend Renew")]
    [InlineData(WorkPermitState.Suspended, "Renew")]
    [InlineData(WorkPermitState.Expired, "Renew")]
    [InlineData(WorkPermitState.Renewed, "")]
    public void AStateAllowsExactlyTheseSteps(WorkPermitState state, string steps) =>
        Assert.Equal(steps, StepsOf(state, isStarted: false));

    /// <summary>Once the crew was at the place, somebody has to give it back.</summary>
    [Theory]
    [InlineData(WorkPermitState.Active, "Suspend Renew HandBack")]
    [InlineData(WorkPermitState.Suspended, "Renew HandBack")]
    [InlineData(WorkPermitState.Expired, "Renew HandBack")]
    [InlineData(WorkPermitState.HandedBack, "Close")]
    [InlineData(WorkPermitState.Closed, "")]
    [InlineData(WorkPermitState.Renewed, "")]
    public void AStartedPermitIsHandedBack(WorkPermitState state, string steps) =>
        Assert.Equal(steps, StepsOf(state, isStarted: true));

    [Fact]
    public void NobodyDecidesAboutAnOwnPermit()
    {
        Assert.True(PermitRules.MayDecide(Approver, Applicant, [Worker]));
        Assert.False(PermitRules.MayDecide(Applicant, Applicant, [Worker]));
        Assert.False(PermitRules.MayDecide(Worker, Applicant, [Worker]));
    }

    [Fact]
    public void APermitFitsOnlyTheWorkThatItWasGivenFor()
    {
        var work = Work();
        var permit = new WorkPermit
        {
            Id = Guid.NewGuid(),
            TenantId = work.TenantId,
            WorkOrderId = work.Id,
            PermitTypeId = Guid.NewGuid(),
            TypeVersionId = Guid.NewGuid(),
            ApplicantId = Applicant,
            ValidFrom = work.CreatedAt,
            ValidUntil = work.CreatedAt.AddHours(1),
            CreatedAt = work.CreatedAt,
            ScopeLocationId = work.LocationId,
            ScopeAssetId = work.AssetId,
            ScopeWorkTypeId = work.WorkTypeId,
            ScopeCategoryId = work.CategoryId,
        };
        Assert.True(PermitRules.Fits(permit, work));

        foreach (var change in (Action<WorkOrder>[])
            [
                changed => changed.LocationId = Guid.NewGuid(),
                changed => changed.AssetId = Guid.NewGuid(),
                changed => changed.WorkTypeId = Guid.NewGuid(),
                changed => changed.CategoryId = null,
            ])
        {
            var other = Work();
            (other.LocationId, other.AssetId, other.WorkTypeId, other.CategoryId) =
                (work.LocationId, work.AssetId, work.WorkTypeId, work.CategoryId);
            change(other);

            Assert.False(PermitRules.Fits(permit, other));
        }
    }

    [Fact]
    public void TheTermsComeBackAsTheyWereStored()
    {
        var terms = new PermitTerms(["Sparks fly"], ["Gas is measured"], ["Fire watch"], [Worker], 12);

        var read = PermitTermsJson.Read(PermitTermsJson.Write(terms));

        Assert.Equivalent(terms, read, strict: true);
    }

    private static string StepsOf(WorkPermitState state, bool isStarted) => string.Join(
        ' ', Enum.GetValues<PermitAction>().Where(action => PermitRules.Allows(state, isStarted, action)));

    private static WorkOrder Work() => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        Year = 2026,
        Sequence = 1,
        IsRequest = false,
        Status = WorkOrderStatus.Assigned,
        FacilityId = Guid.NewGuid(),
        Priority = WorkPriority.Medium,
        Title = "Weld the pipe",
        Description = "In the cellar.",
        CreatedBy = Applicant,
        CreatedAt = DateTimeOffset.UnixEpoch,
        LocationId = Guid.NewGuid(),
        AssetId = Guid.NewGuid(),
        WorkTypeId = Guid.NewGuid(),
        CategoryId = Guid.NewGuid(),
    };
}
