using ProteoFM.Modules.Data;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What the next piece of work waits for.</summary>
public enum RecurrenceMode
{
    /// <summary>The day in the calendar, whatever happens to the earlier work.</summary>
    Calendar,

    /// <summary>The closing of the latest piece of work.</summary>
    Closing,
}

/// <summary>What the distance between two pieces of work is counted in.</summary>
public enum RecurrenceUnit
{
    Day,
    Week,
    Month,
}

/// <summary>The one place that counts from a day to a later one, for repeated work and for maintenance.</summary>
internal static class RecurrenceDistance
{
    private const int DaysOfWeek = 7;
    private static readonly DateOnly ShortestMonth = new(2001, 2, 1);

    /// <summary>Always counts from the same first day, so a 31st comes back after a short month.</summary>
    public static DateOnly After(this RecurrenceUnit unit, DateOnly day, int every, int steps) => unit switch
    {
        RecurrenceUnit.Day => day.AddDays(every * steps),
        RecurrenceUnit.Week => day.AddDays(every * steps * DaysOfWeek),
        RecurrenceUnit.Month => day.AddMonths(every * steps),
        _ => throw new InvalidOperationException($"Unknown unit {unit}."),
    };

    /// <summary>The fewest days between two dates of a rule.</summary>
    public static int ShortestDays(this RecurrenceUnit unit, int every) =>
        unit.After(ShortestMonth, every, 1).DayNumber - ShortestMonth.DayNumber;
}

/// <summary>Why a version of a rule no longer counts.</summary>
public enum RecurrenceOutcome
{
    /// <summary>A person changed the rule. The next version counts.</summary>
    Replaced,

    /// <summary>A person stopped it.</summary>
    Stopped,

    /// <summary>Nothing can follow: the end date is reached, or the place, the asset or the work is gone.</summary>
    Finished,
}

/// <summary>The day and the moment at which work is due to be made.</summary>
/// <param name="On">The day at the site. It names the period, whatever happens to the clock.</param>
/// <param name="At">The moment.</param>
public readonly record struct Occurrence(DateOnly On, DateTimeOffset At);

/// <summary>One version of the rule by which work is made again from a source.</summary>
public sealed class Recurrence : ITenantOwned
{
    public const int LongestDistance = 365;
    public const int LastMinute = 1439;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The work whose fields are copied.</summary>
    public required Guid SourceId { get; init; }

    /// <summary>1, 2, 3 and so on for one source.</summary>
    public required int Number { get; init; }

    public required RecurrenceMode Mode { get; init; }

    public required RecurrenceUnit Unit { get; init; }

    public required int Every { get; init; }

    /// <summary>The minute of the day at the site. Set exactly for a rule by calendar.</summary>
    public int? LocalMinute { get; init; }

    /// <summary>The last day on which work is made.</summary>
    public DateOnly? EndsOn { get; init; }

    /// <summary>The day from which a rule by calendar counts. It never moves, so a 31st comes back after a short month.</summary>
    public required DateOnly AnchorOn { get; init; }

    /// <summary>The latest piece of work: the source, or what the rule made last.</summary>
    public required Guid LatestId { get; set; }

    /// <summary>
    /// The last day at the site for which the rule or an earlier version made work. No version makes it or an earlier day
    /// again.
    /// </summary>
    public DateOnly? LastOn { get; set; }

    /// <summary>The day of the next piece of work. Empty while a rule waits for a closing, and after its end.</summary>
    public DateOnly? NextOn { get; private set; }

    public DateTimeOffset? NextAt { get; private set; }

    public DateTimeOffset? EndedAt { get; private set; }

    public RecurrenceOutcome? Outcome { get; private set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The first day after the given moment and after the last day that was made.</summary>
    public Occurrence NextByCalendar(TimeZoneInfo zone, DateTimeOffset now)
    {
        for (var step = 1; ; step++)
        {
            var day = After(AnchorOn, step);
            var at = WorkingTime.ToUtc(day, LocalMinute ?? 0, zone);
            if (at > now && !IsMade(day))
            {
                return new(day, at);
            }
        }
    }

    /// <summary>One distance after the closing, or the first multiple of it that was not made, at the same time of the day.</summary>
    public Occurrence NextAfterClosing(TimeZoneInfo zone, DateTimeOffset closedAt)
    {
        var local = TimeZoneInfo.ConvertTime(closedAt, zone).DateTime;
        var closedOn = DateOnly.FromDateTime(local);
        var step = 1;
        while (IsMade(After(closedOn, step)))
        {
            step++;
        }

        var day = After(closedOn, step);
        return new(day, WorkingTime.ToUtc(day, (int)local.TimeOfDay.TotalMinutes, zone));
    }

    /// <summary>Notes the work that was made for every day until now, and waits for what comes next.</summary>
    public void Follow(Guid madeId, TimeZoneInfo zone, DateTimeOffset now)
    {
        LatestId = madeId;
        if (Mode is RecurrenceMode.Closing)
        {
            LastOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            AwaitClosing();
            return;
        }

        LastOn = NextOn;
        var next = NextByCalendar(zone, now);
        for (var step = 1; After(AnchorOn, step) < next.On; step++)
        {
            LastOn = After(AnchorOn, step);
        }

        Await(next, now);
    }

    /// <summary>Waits for the given moment, or ends the rule when that is after its last day.</summary>
    public void Await(Occurrence next, DateTimeOffset now)
    {
        if (next.On > EndsOn)
        {
            End(RecurrenceOutcome.Finished, now);
            return;
        }

        (NextOn, NextAt) = (next.On, next.At);
    }

    /// <summary>Waits for the closing of the latest work.</summary>
    public void AwaitClosing() => (NextOn, NextAt) = (null, null);

    public void End(RecurrenceOutcome outcome, DateTimeOffset now)
    {
        AwaitClosing();
        (Outcome, EndedAt) = (outcome, now);
    }

    private bool IsMade(DateOnly day) => day <= LastOn;

    private DateOnly After(DateOnly day, int steps) => Unit.After(day, Every, steps);
}
