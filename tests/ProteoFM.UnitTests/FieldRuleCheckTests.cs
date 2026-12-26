using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.UnitTests;

public sealed class FieldRuleCheckTests
{
    private static readonly Guid Id = new("00000300-0000-0000-0000-000000000001");
    private static readonly Guid Other = new("00000300-0000-0000-0000-000000000002");

    public static TheoryData<FieldCondition> Complete => new()
    {
        new FieldCondition(Id, FieldStage.Create, FieldConditionKind.AllowedGroups, TeamIds: [Other]),
        new FieldCondition(Id, FieldStage.Create, FieldConditionKind.AuthorizedPerson, MemberId: Other),
        new FieldCondition(
            Id, FieldStage.Create, FieldConditionKind.Place, Target: PlaceTarget.Facility, RadiusMeters: 300, KeepDays: 30),
        new FieldCondition(Id, FieldStage.Start, FieldConditionKind.DocumentRead, Subject: "Lockout"),
        new FieldCondition(Id, FieldStage.Start, FieldConditionKind.LivePicture),
        new FieldCondition(Id, FieldStage.Step, FieldConditionKind.Evidence),
        new FieldCondition(
            Id, FieldStage.HandIn, FieldConditionKind.FinalMeasurement, Quantity: MeasuredQuantity.Pressure,
            Unit: MeasuredUnit.Bar, Least: 1, Most: 1),
        new FieldCondition(Id, FieldStage.HandIn, FieldConditionKind.SolutionNote, LeastCharacters: 4_000),
    };

    [Theory]
    [MemberData(nameof(Complete))]
    public void ACompleteConditionHasNoFault(FieldCondition condition) => Assert.Empty(FieldRuleCheck.FaultsOf([condition]));

    [Theory]
    [InlineData(FieldConditionKind.LivePicture, FieldStage.Create)]
    [InlineData(FieldConditionKind.Evidence, FieldStage.Create)]
    [InlineData(FieldConditionKind.SoundRecording, FieldStage.Create)]
    [InlineData(FieldConditionKind.ReporterSignature, FieldStage.Start)]
    [InlineData(FieldConditionKind.FinalMeasurement, FieldStage.Step)]
    [InlineData(FieldConditionKind.SolutionNote, FieldStage.Start)]
    public void AStageThatCannotMeetTheKindIsAFault(FieldConditionKind kind, FieldStage stage) =>
        Assert.Contains(
            new FieldRuleFault(FieldRuleFaultKind.WrongStage, Id), FieldRuleCheck.FaultsOf([new(Id, stage, kind)]));

    [Fact]
    public void MissingAndUnusedFieldsAreNamed()
    {
        var faults = FieldRuleCheck.FaultsOf(
        [
            new(Id, FieldStage.Start, FieldConditionKind.Place, RadiusMeters: 300, KeepDays: 30, LeastCharacters: 5),
            new(Other, FieldStage.Start, FieldConditionKind.AllowedGroups, TeamIds: []),
        ]);

        Assert.Equal(
            [
                new(FieldRuleFaultKind.MissingField, Id, "target"),
                new(FieldRuleFaultKind.UnusedField, Id, "leastCharacters"),
                new(FieldRuleFaultKind.MissingField, Other, "teamIds"),
            ],
            faults);
    }

    [Theory]
    [InlineData(9, 30, "radiusMeters")]
    [InlineData(100_001, 30, "radiusMeters")]
    [InlineData(300, 0, "keepDays")]
    [InlineData(300, 366, "keepDays")]
    public void AValueOutOfItsRangeIsAFault(int radius, int days, string field) => Assert.Equal(
        [new(FieldRuleFaultKind.WrongValue, Id, field)],
        FieldRuleCheck.FaultsOf(
        [
            new(
                Id, FieldStage.Start, FieldConditionKind.Place, Target: PlaceTarget.Asset, RadiusMeters: radius,
                KeepDays: days),
        ]));

    [Fact]
    public void AMeasurementNeedsAUnitOfItsQuantityAndLimitsInOrder() => Assert.Equal(
        [new(FieldRuleFaultKind.WrongValue, Id, "unit"), new(FieldRuleFaultKind.WrongValue, Id, "most")],
        FieldRuleCheck.FaultsOf(
        [
            new(
                Id, FieldStage.HandIn, FieldConditionKind.FinalMeasurement, Quantity: MeasuredQuantity.Temperature,
                Unit: MeasuredUnit.Bar, Least: 5, Most: 4),
        ]));

    [Fact]
    public void TheSameIdAndTheSameQuestionTwiceAreFaults()
    {
        Assert.Contains(
            new FieldRuleFault(FieldRuleFaultKind.DuplicateId, Id),
            FieldRuleCheck.FaultsOf(
            [
                new(Id, FieldStage.Start, FieldConditionKind.Evidence),
                new(Id, FieldStage.HandIn, FieldConditionKind.Evidence),
            ]));
        Assert.Equal(
            [new(FieldRuleFaultKind.Twice, Other)],
            FieldRuleCheck.FaultsOf(
            [
                new(Id, FieldStage.Start, FieldConditionKind.DocumentRead, Subject: "Lockout"),
                new(Other, FieldStage.Start, FieldConditionKind.DocumentRead, Subject: " Lockout "),
            ]));
    }

    [Fact]
    public void AnyPhotoAndALivePictureAtTheSameDeliveryContradictEachOther()
    {
        var photo = CategoryWith(requiresPhoto: true);
        var other = CategoryWith(requiresPhoto: false);
        FieldCondition[] conditions =
        [
            new(Id, FieldStage.HandIn, FieldConditionKind.LivePicture),
            new(Other, FieldStage.Start, FieldConditionKind.LivePicture),
        ];

        Assert.Equal(
            [new(FieldRuleFaultKind.CategoryConflict, Id, null, photo.Id, photo.Name)],
            FieldRuleConflicts.Find(conditions, [photo, other]));
    }

    [Fact]
    public void ConditionsComeBackFromTheDatabaseAsTheyWere()
    {
        foreach (var condition in Complete.Select(row => row.Data))
        {
            var read = Assert.Single(FieldRuleJson.Read(FieldRuleJson.Write([condition])));

            Assert.Equal(condition.TeamIds, read.TeamIds);
            Assert.Equal(condition with { TeamIds = null }, read with { TeamIds = null });
        }
    }

    private static RequestCategory CategoryWith(bool requiresPhoto) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        Name = $"Photo {requiresPhoto}",
        Priority = WorkPriority.Medium,
        RequiresPhoto = requiresPhoto,
        CreatedAt = DateTimeOffset.UnixEpoch,
    };
}
