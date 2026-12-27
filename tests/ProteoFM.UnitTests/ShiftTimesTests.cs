using System.Globalization;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.UnitTests;

public sealed class ShiftTimesTests
{
    private const int Hour = 60;
    private const int Saturday = 6;

    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly DateTimeOffset Morning = At("2026-06-01T08:00+02:00");

    [Fact]
    public void AShiftThatPassesMidnightIsOneShift()
    {
        var night = NewShift(22 * Hour, 6 * Hour, 1);

        var found = Assert.Single(ShiftTimes.Between(night, new(2026, 6, 1), new(2026, 6, 7), Berlin));

        Assert.Equal(new DateOnly(2026, 6, 1), found.On);
        Assert.Equal(Slot("2026-06-01T22:00+02:00", "2026-06-02T06:00+02:00"), found.Time);
    }

    [Fact]
    public void AShiftFromMidnightToMidnightIsAWholeDay()
    {
        var found = Assert.Single(ShiftTimes.Between(NewShift(0, 0, 1), new(2026, 6, 1), new(2026, 6, 1), Berlin));

        Assert.Equal(24 * Hour, found.Time.Minutes);
    }

    [Theory]
    [InlineData("2026-03-28", 7)] // summer time begins in this night
    [InlineData("2026-10-24", 9)] // summer time ends in this night
    [InlineData("2026-06-06", 8)]
    public void TheClockChangeBelongsToTheLengthOfTheNight(string on, int hours)
    {
        var day = DateOnly.Parse(on, CultureInfo.InvariantCulture);

        var found = Assert.Single(ShiftTimes.Between(NewShift(22 * Hour, 6 * Hour, Saturday), day, day, Berlin));

        Assert.Equal(hours * Hour, found.Time.Minutes);
    }

    [Fact]
    public void AShiftInTheHourThatTheClockLeavesOutIsNotThere()
    {
        var day = new DateOnly(2026, 3, 29);

        Assert.Empty(ShiftTimes.Between(NewShift(2 * Hour, 3 * Hour, 7), day, day, Berlin));
        Assert.Single(ShiftTimes.Between(NewShift(2 * Hour, 3 * Hour, 7), day.AddDays(7), day.AddDays(7), Berlin));
    }

    [Fact]
    public void AShiftStartsOnlyOnItsDays()
    {
        var found = ShiftTimes.Between(NewShift(8 * Hour, 16 * Hour, 1, 7), new(2026, 6, 1), new(2026, 6, 14), Berlin);

        Assert.Equal(
            [new DateOnly(2026, 6, 1), new(2026, 6, 7), new(2026, 6, 8), new(2026, 6, 14)],
            found.Select(row => row.On));
    }

    [Fact]
    public void WhatIsTakenLeavesTheRestFree()
    {
        var free = ShiftTimes.Free(Part(0, 480), [Part(300, 360), Part(60, 120), Part(90, 180), Part(450, 600), Part(-60, 0)]);

        Assert.Equal([Part(0, 60), Part(180, 300), Part(360, 450)], free);
    }

    [Fact]
    public void ATakenPeriodLeavesNothing()
    {
        Assert.Empty(ShiftTimes.Free(Part(0, 480), [Part(-10, 500)]));
        Assert.Equal([Part(0, 480)], ShiftTimes.Free(Part(0, 480), []));
    }

    [Theory]
    [InlineData(60, 0, 0)]
    [InlineData(61, 0, 120)] // the first gap is too short
    [InlineData(60, 30, 120)] // only half of the first gap is left
    [InlineData(60, 150, 150)]
    [InlineData(200, 0, null)]
    public void TheFirstGapThatIsLongEnoughCounts(int minutes, int notBefore, int? expected)
    {
        var start = ShiftTimes.FirstStart([Part(120, 300), Part(0, 60)], minutes, Morning.AddMinutes(notBefore));

        Assert.Equal(expected is { } found ? Morning.AddMinutes(found) : null, start);
    }

    private static Shift NewShift(int start, int end, params int[] weekdays) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        FacilityId = Guid.NewGuid(),
        Name = "Shift",
        StartMinute = start,
        EndMinute = end,
        Weekdays = [.. weekdays],
        CreatedAt = Morning,
    };

    private static TimeSlot Part(int from, int to) => new(Morning.AddMinutes(from), Morning.AddMinutes(to));

    private static TimeSlot Slot(string from, string to) => new(At(from), At(to));

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
