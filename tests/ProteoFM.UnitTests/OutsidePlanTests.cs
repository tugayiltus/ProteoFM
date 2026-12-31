using ProteoFM.Modules.Workforce;

namespace ProteoFM.UnitTests;

/// <summary>A27 (ADR-0081): when the proof of a skill counts, with a word from outside.</summary>
public sealed class OutsidePlanTests
{
    private static readonly DateTimeOffset Start = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSlot Own = SlotOf(0, 100);

    [Fact]
    public void WithoutAWordFromOutsideOurOwnDaysCount() =>
        Assert.Equal([Own], OutsidePlan.Merge([Own], [], SlotOf));

    [Fact]
    public void AnUndecidedProofOnlyTakesDaysAway()
    {
        Assert.Equal([SlotOf(50, 100)], OutsidePlan.Merge([Own], [ProofOf(50, 200)], SlotOf));
        Assert.Empty(OutsidePlan.Merge([], [ProofOf(0, 100)], SlotOf));
        Assert.Empty(OutsidePlan.Merge([Own], [ProofOf(0, 100, isWithdrawn: true)], SlotOf));
    }

    [Fact]
    public void AnAcceptedProofCountsAndAnIgnoredOneDoesNot()
    {
        Assert.Contains(SlotOf(0, 300), OutsidePlan.Merge([Own], [ProofOf(0, 300, isAccepted: true)], SlotOf));
        Assert.Equal([Own], OutsidePlan.Merge([Own], [ProofOf(0, 10, isAccepted: false)], SlotOf));
    }

    private static TimeSlot SlotOf(int first, int last) => new(Start.AddDays(first), Start.AddDays(last));

    private static TimeSlot SlotOf(OutsideCertificate row) =>
        new(MidnightOf(row.ValidFrom), MidnightOf(row.ValidUntil!.Value.AddDays(1)));

    private static DateTimeOffset MidnightOf(DateOnly day) => new(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    /// <param name="last">The day after the last one.</param>
    private static OutsideCertificate ProofOf(int first, int last, bool isWithdrawn = false, bool? isAccepted = null)
    {
        var today = DateOnly.FromDateTime(Start.UtcDateTime);
        var row = new OutsideCertificate
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            OutsidePersonId = Guid.NewGuid(),
            MembershipId = Guid.NewGuid(),
            SourceSystem = "staff",
            RecordKey = "C-1",
            ReceivedAt = Start,
            SkillId = Guid.NewGuid(),
            ValidFrom = today.AddDays(first),
            ValidUntil = today.AddDays(last - 1),
            IsWithdrawn = isWithdrawn,
        };
        row.Judge(OutsideConflictReason.Qualification);
        if (isAccepted is { } decision)
        {
            row.Decide(decision, Guid.NewGuid(), Start);
        }

        return row;
    }
}
