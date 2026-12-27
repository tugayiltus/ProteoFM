using ProteoFM.Modules.Costs;

namespace ProteoFM.UnitTests;

/// <summary>Which rate counts for an hour (ADR-0068).</summary>
public sealed class RateBookTests
{
    private static readonly DateOnly Day = new(2026, 5, 10);
    private static readonly Guid Person = Guid.NewGuid();
    private static readonly Guid Welding = Guid.NewGuid();
    private static readonly Guid Cooling = Guid.NewGuid();
    private static readonly Guid Site = Guid.NewGuid();

    [Fact]
    public void ThePersonComesBeforeTheSkillAndTheSkillBeforeTheSite()
    {
        var site = Rate(100, facility: Site);
        var welding = Rate(200, skill: Welding);
        var cooling = Rate(250, skill: Cooling);
        var person = Rate(50, person: Person);

        Assert.Same(site, Find([site]));
        Assert.Same(welding, Find([site, welding]));
        Assert.Same(cooling, Find([site, welding, cooling]));
        Assert.Same(person, Find([site, welding, cooling, person]));
    }

    [Fact]
    public void TheLatestStartedVersionCounts()
    {
        var old = Rate(100, facility: Site, startsOn: Day.AddDays(-9));
        var today = Rate(110, facility: Site, startsOn: Day);
        var tomorrow = Rate(120, facility: Site, startsOn: Day.AddDays(1));
        var corrected = Rate(115, facility: Site, startsOn: Day, minute: 1);

        Assert.Same(today, Find([tomorrow, today, old]));
        Assert.Same(corrected, Find([corrected, today, old]));
        Assert.Null(Find([tomorrow]));
    }

    [Fact]
    public void ARateOfSomebodyElseDoesNotCount() =>
        Assert.Null(Find([Rate(1, person: Guid.NewGuid()), Rate(2, skill: Guid.NewGuid()), Rate(3, facility: Guid.NewGuid())]));

    private static RateVersion? Find(RateVersion[] rates) => RateBook.Find(rates, Day, Person, [Welding, Cooling], Site);

    private static RateVersion Rate(
        decimal amount, Guid? person = null, Guid? skill = null, Guid? facility = null, DateOnly? startsOn = null,
        int minute = 0) => new()
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.Empty,
            MembershipId = person,
            SkillId = skill,
            FacilityId = facility,
            HourlyRate = amount,
            Currency = "TRY",
            StartsOn = startsOn ?? Day.AddDays(-30),
            CreatedBy = Guid.Empty,
            CreatedAt = new DateTimeOffset(2026, 1, 1, 0, minute, 0, TimeSpan.Zero),
        };
}
