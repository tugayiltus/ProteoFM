using ProteoFM.Modules.Purchasing;

namespace ProteoFM.UnitTests;

public sealed class PurchaseRulesTests
{
    /// <summary>What each state allows while nothing was received. Nothing else is allowed.</summary>
    [Theory]
    [InlineData(PurchaseOrderState.Draft, "Change Submit Cancel")]
    [InlineData(PurchaseOrderState.Submitted, "Decide Cancel")]
    [InlineData(PurchaseOrderState.Approved, "Revise Send Cancel")]
    [InlineData(PurchaseOrderState.Rejected, "Revise Cancel")]
    [InlineData(PurchaseOrderState.Sent, "Revise RecordAnswer Receive Cancel")]
    [InlineData(PurchaseOrderState.Accepted, "Revise RecordAnswer Receive Cancel")]
    [InlineData(PurchaseOrderState.Declined, "Revise Cancel")]
    [InlineData(PurchaseOrderState.PartlyReceived, "RecordAnswer Receive Cancel")]
    [InlineData(PurchaseOrderState.Received, "")]
    [InlineData(PurchaseOrderState.Closed, "")]
    public void AStateAllowsOnlyItsSteps(PurchaseOrderState state, string expected) => Assert.Equal(
        expected,
        string.Join(' ', Enum.GetValues<PurchaseOrderAction>().Where(action => PurchaseRules.Allows(state, action))));

    [Fact]
    public void EveryStateIsNamedAbove() => Assert.Equal(10, Enum.GetValues<PurchaseOrderState>().Length);

    /// <summary>E12-T: goods belong to the version that was approved, so that version stays once something arrived.</summary>
    [Fact]
    public void NoVersionFollowsAfterGoodsArrived() => Assert.DoesNotContain(
        Enum.GetValues<PurchaseOrderState>(),
        state => PurchaseRules.Allows(state, PurchaseOrderAction.Revise, anythingReceived: true));

    [Theory]
    [InlineData(PurchaseOrderState.Sent, PurchaseUpdateKind.Accepted, PurchaseOrderState.Accepted)]
    [InlineData(PurchaseOrderState.Sent, PurchaseUpdateKind.Declined, PurchaseOrderState.Declined)]
    [InlineData(PurchaseOrderState.Sent, PurchaseUpdateKind.Shipped, null)]
    [InlineData(PurchaseOrderState.Accepted, PurchaseUpdateKind.Accepted, null)]
    [InlineData(PurchaseOrderState.Accepted, PurchaseUpdateKind.Declined, PurchaseOrderState.Declined)]
    [InlineData(PurchaseOrderState.Accepted, PurchaseUpdateKind.Shipped, PurchaseOrderState.Accepted)]
    [InlineData(PurchaseOrderState.PartlyReceived, PurchaseUpdateKind.Declined, null)]
    [InlineData(PurchaseOrderState.PartlyReceived, PurchaseUpdateKind.Shipped, PurchaseOrderState.PartlyReceived)]
    [InlineData(PurchaseOrderState.Declined, PurchaseUpdateKind.Accepted, null)]
    [InlineData(PurchaseOrderState.Closed, PurchaseUpdateKind.Shipped, null)]
    public void AnAnswerOfTheVendorFitsTheState(
        PurchaseOrderState state, PurchaseUpdateKind answer, PurchaseOrderState? expected) =>
        Assert.Equal(expected, PurchaseRules.After(state, answer));

    [Theory]
    [InlineData(true, true, true, PurchaseOrderState.Received)]
    [InlineData(true, false, true, PurchaseOrderState.PartlyReceived)]
    [InlineData(false, false, true, PurchaseOrderState.Accepted)]
    [InlineData(false, false, false, PurchaseOrderState.Sent)]
    public void TheGoodsDecideTheState(bool any, bool all, bool wasAccepted, PurchaseOrderState expected) =>
        Assert.Equal(expected, PurchaseRules.AfterReceipt(any, all, wasAccepted));
}
