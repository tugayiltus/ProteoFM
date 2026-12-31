using ProteoFM.Modules.LocationSharing;

namespace ProteoFM.UnitTests;

/// <summary>When nobody may collect positions of a person any more, and how a position is marked.</summary>
public sealed class SharingRulesTests
{
    private const int Sampling = 60;

    private static readonly DateTimeOffset Start = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ShiftEnd = Start.AddHours(8);
    private static readonly SharingFacts Fine = new(
        WorksAtSite: true, SignedInUntil: Start.AddHours(10), AbsentFrom: null, ShiftEndsAt: ShiftEnd, WithdrawnAt: null);

    public static TheoryData<SharingFacts, SharingEndReason, double> Ends => new()
    {
        { Fine with { WorksAtSite = false }, SharingEndReason.MembershipEnded, 2 },
        { Fine with { SignedInUntil = null }, SharingEndReason.SignedOut, 2 },
        { Fine with { SignedInUntil = Start.AddHours(1) }, SharingEndReason.SignedOut, 1 },
        { Fine with { AbsentFrom = Start.AddHours(1) }, SharingEndReason.Absent, 1 },
        { Fine with { ShiftEndsAt = null }, SharingEndReason.ShiftOver, 2 },
        { Fine with { ShiftEndsAt = Start.AddHours(1) }, SharingEndReason.ShiftOver, 1 },
        { Fine with { WithdrawnAt = Start.AddHours(1) }, SharingEndReason.PolicyWithdrawn, 1 },
    };

    [Fact]
    public void ItGoesOnUntilTheEndOfTheShift()
    {
        Assert.Null(SharingRules.FindEnd(NewSession(), Fine, ShiftEnd.AddTicks(-1)));
        Assert.Equal(
            new SharingEnd(ShiftEnd, SharingEndReason.ShiftOver), SharingRules.FindEnd(NewSession(), Fine, ShiftEnd));
    }

    [Theory]
    [MemberData(nameof(Ends))]
    public void EveryLostConditionEndsIt(SharingFacts facts, SharingEndReason reason, double hours) => Assert.Equal(
        new SharingEnd(Start.AddHours(hours), reason),
        SharingRules.FindEnd(NewSession(), facts, Start.AddHours(2)));

    [Fact]
    public void AShiftThatGetsLongerLaterDoesNotShareMore() => Assert.Equal(
        new SharingEnd(ShiftEnd, SharingEndReason.ShiftOver),
        SharingRules.FindEnd(NewSession(), Fine with { ShiftEndsAt = ShiftEnd.AddHours(1) }, ShiftEnd));

    [Fact]
    public void TheEarliestReasonCountsAndNoneIsBeforeTheStart()
    {
        var facts = Fine with { AbsentFrom = Start.AddHours(-1), WithdrawnAt = Start.AddHours(1) };

        Assert.Equal(
            new SharingEnd(Start, SharingEndReason.Absent),
            SharingRules.FindEnd(NewSession(), facts, Start.AddHours(2)));
    }

    [Theory]
    [InlineData(180, false)]
    [InlineData(181, true)]
    public void APointIsOldAfterTwoMissedSamples(int seconds, bool isOld) =>
        Assert.Equal(isOld, SharingRules.IsOld(Start, Start.AddSeconds(seconds), Sampling));

    [Theory]
    [InlineData(100, false)]
    [InlineData(100.1, true)]
    public void APointIsInaccurateBeyondAHundredMeters(double meters, bool isInaccurate) =>
        Assert.Equal(isInaccurate, SharingRules.IsInaccurate(meters));

    private static SharingSession NewSession() => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        MembershipId = Guid.NewGuid(),
        FacilityId = Guid.NewGuid(),
        ShiftId = Guid.NewGuid(),
        ShiftOn = DateOnly.FromDateTime(Start.Date),
        EndsAt = ShiftEnd,
        SignInId = Guid.NewGuid(),
        PolicyNumber = 1,
        ConsentedAt = Start,
        StartedAt = Start,
        ActiveSince = Start,
    };
}
