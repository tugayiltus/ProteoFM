using ProteoFM.Modules.Workforce;

namespace ProteoFM.UnitTests;

public sealed class CandidateOrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid First = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = new("00000000-0000-0000-0000-000000000002");

    [Fact]
    public void TheEarliestTimeComesBeforeTheLoad() =>
        AssertChosen(Second, Person(First, start: 60, booked: 0), Person(Second, start: 0, booked: 400));

    [Fact]
    public void AtTheSameTimeTheLowerLoadCounts() =>
        AssertChosen(Second, Person(First, booked: 120), Person(Second, booked: 60));

    [Fact]
    public void WithEverythingEqualTheSamePersonIsAlwaysChosen()
    {
        AssertChosen(First, Person(First), Person(Second));
        AssertChosen(First, Person(Second), Person(First));
    }

    [Fact]
    public void AFreerPersonWithoutTheSkillDoesNotCount() =>
        AssertChosen(Second, Person(First) with { HasSkills = false }, Person(Second, start: 300, booked: 400));

    [Fact]
    public void AFreerPersonOfAnotherZoneOrWithoutAValidQualificationDoesNotCount()
    {
        AssertChosen(Second, Person(First) with { ServesZone = false }, Person(Second, start: 300, booked: 400));
        AssertChosen(Second, Person(First) with { IsQualified = false }, Person(Second, start: 300, booked: 400));
    }

    [Fact]
    public void TheFirstFilterThatLeavesNobodyIsTheReason()
    {
        var busy = Person(First) with { EarliestStart = null };
        var unproved = busy with { IsQualified = false };
        var unskilled = unproved with { HasSkills = false };
        var other = unskilled with { DoesWorkType = false };
        var foreign = other with { ServesZone = false };

        AssertRefused("schedule.no_permission");
        AssertRefused("schedule.no_zone", foreign);
        AssertRefused("schedule.no_work_type", foreign, other);
        AssertRefused("schedule.no_skill", foreign, other, unskilled);
        AssertRefused("schedule.not_qualified", foreign, other, unskilled, unproved);
        AssertRefused("schedule.no_time", foreign, other, unskilled, unproved, busy);
    }

    private static Candidate Person(Guid id, int start = 0, int booked = 0) =>
        new(id, true, true, Now.AddMinutes(start), booked);

    private static void AssertChosen(Guid expected, params Candidate[] people)
    {
        var choice = CandidateOrder.Choose(people);

        Assert.Equal(expected, choice.Candidate?.MembershipId);
        Assert.Null(choice.Refusal);
    }

    private static void AssertRefused(string expected, params Candidate[] people)
    {
        var choice = CandidateOrder.Choose(people);

        Assert.Null(choice.Candidate);
        Assert.Equal(expected, choice.Refusal);
    }
}
