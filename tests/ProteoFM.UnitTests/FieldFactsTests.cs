using ProteoFM.Modules.FieldRules;

namespace ProteoFM.UnitTests;

public sealed class FieldFactsTests
{
    private static readonly Guid Id = Guid.CreateVersion7();
    private static readonly FieldFacts Nobody = new(null, [], [], []);

    /// <summary>Whatever is added to the list of kinds needs a code, and it is never met by nothing.</summary>
    [Fact]
    public void WithoutFactsEveryKindIsRefusedWithItsOwnCode()
    {
        var codes = Enum.GetValues<FieldConditionKind>()
            .Select(kind => Nobody.RefusalOf(new FieldCondition(Id, FieldStage.HandIn, kind, LeastCharacters: 1))).ToList();

        Assert.All(codes, code => Assert.StartsWith("field_rule.", code, StringComparison.Ordinal));
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void APersonWithoutAMembershipIsNotTheAuthorizedOne() => Assert.Equal(
        "field_rule.wrong_person",
        Nobody.RefusalOf(new FieldCondition(Id, FieldStage.Start, FieldConditionKind.AuthorizedPerson)));

    [Fact]
    public void AProofCountsOnlyForItsConditionAndItsUnit()
    {
        var condition = new FieldCondition(
            Id, FieldStage.HandIn, FieldConditionKind.FinalMeasurement, Quantity: MeasuredQuantity.Acidity,
            Unit: MeasuredUnit.Ph);

        Assert.Null((Nobody with { Proofs = [Measured(Id, MeasuredUnit.Ph)] }).RefusalOf(condition));
        Assert.NotNull((Nobody with { Proofs = [Measured(Id, MeasuredUnit.Bar)] }).RefusalOf(condition));
        Assert.NotNull((Nobody with { Proofs = [Measured(Guid.NewGuid(), MeasuredUnit.Ph)] }).RefusalOf(condition));
    }

    private static FieldProof Measured(Guid condition, MeasuredUnit unit) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = Guid.CreateVersion7(),
        WorkOrderId = Guid.CreateVersion7(),
        FieldRuleVersionId = Guid.CreateVersion7(),
        ConditionId = condition,
        Kind = FieldConditionKind.FinalMeasurement,
        RecordedBy = Guid.CreateVersion7(),
        RecordedAt = DateTimeOffset.UnixEpoch,
        Value = 7,
        Unit = unit,
    };
}
