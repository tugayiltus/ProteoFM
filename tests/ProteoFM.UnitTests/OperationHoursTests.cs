using ProteoFM.Modules.Reports;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.UnitTests;

public sealed class OperationHoursTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    [Fact]
    public void TheSameMomentHasAnotherHourInAnotherZone()
    {
        var moment = new DateTimeOffset(2027, 1, 12, 7, 30, 0, TimeSpan.Zero);

        Assert.Equal((7, 8, 10), (
            OperationHours.Of(moment, TimeZoneInfo.Utc), OperationHours.Of(moment, Berlin), OperationHours.Of(moment, Istanbul)));
    }

    [Fact]
    public void ATimeIsCutAtEachFullHour()
    {
        var start = new DateTimeOffset(2027, 1, 12, 7, 30, 0, TimeSpan.Zero);

        Assert.Equal(
            [(8, TimeSpan.FromMinutes(30)), (9, TimeSpan.FromHours(1)), (10, TimeSpan.FromMinutes(15))],
            OperationHours.Split(start, start.AddMinutes(105), Berlin));
        Assert.Empty(OperationHours.Split(start, start, Berlin));
    }

    /// <summary>On 28 March 2027 the clock of Berlin goes from 02:00 to 03:00, and on 31 October from 03:00 back to 02:00.</summary>
    [Fact]
    public void TheHourThatIsLeftOutGetsNothingAndTheOneThatComesTwiceBothLengths()
    {
        var spring = new DateTimeOffset(2027, 3, 28, 0, 0, 0, TimeSpan.Zero);
        var autumn = new DateTimeOffset(2027, 10, 30, 23, 0, 0, TimeSpan.Zero);

        Assert.Equal([1, 3, 4], OperationHours.Split(spring, spring.AddHours(3), Berlin).Select(part => part.Hour));
        Assert.Equal([1, 2, 2, 3], OperationHours.Split(autumn, autumn.AddHours(4), Berlin).Select(part => part.Hour));
    }

    [Fact]
    public void ANightShiftOfTheDayBeforeIsStillOnInTheMorning()
    {
        // 11 January 2027 is a Monday. The shift begins at 22:00 on Mondays only and ends at 06:00.
        var shift = new Shift
        {
            Id = Guid.NewGuid(),
            TenantId = Guid.NewGuid(),
            FacilityId = Guid.NewGuid(),
            Name = "Night",
            StartMinute = 22 * 60,
            EndMinute = 6 * 60,
            Weekdays = [1],
            CreatedAt = default,
        };
        var tuesday = new DateTimeOffset(2027, 1, 12, 0, 0, 0, TimeSpan.Zero);

        Assert.True(OperationHours.IsIn(shift, tuesday.AddHours(5), TimeZoneInfo.Utc));
        Assert.False(OperationHours.IsIn(shift, tuesday.AddHours(6), TimeZoneInfo.Utc));
        Assert.False(OperationHours.IsIn(shift, tuesday.AddHours(23), TimeZoneInfo.Utc));
    }
}
