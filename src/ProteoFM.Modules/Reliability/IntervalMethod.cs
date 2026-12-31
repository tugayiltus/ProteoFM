using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <summary>How often a plan comes.</summary>
public readonly record struct PlanInterval(RecurrenceUnit Unit, int Every)
{
    private const int DaysOfWeek = 7;

    /// <summary>The days of a month on average.</summary>
    private const double DaysOfMonth = 365.25 / 12;

    public double Days => Unit switch
    {
        RecurrenceUnit.Day => Every,
        RecurrenceUnit.Week => Every * DaysOfWeek,
        RecurrenceUnit.Month => Every * DaysOfMonth,
        _ => throw new InvalidOperationException($"Unknown unit {Unit}."),
    };
}

/// <summary>
/// The written method behind the proposals (ADR-0084): maintenance comes twice in the usual time between two failures, and
/// one step never more than halves or doubles the interval. Change <see cref="Version"/> with every change here.
/// </summary>
public static class IntervalMethod
{
    public const string Name = "half_time_between_failures";
    public const int Version = 1;
    public const int LongestPeriodDays = 365;
    public const int MinimumDays = 180;
    public const int MinimumFailures = RiskMethod.MinimumFailures;

    private const double ShareOfTime = 0.5;
    private const double LargestStep = 2;

    /// <summary>A smaller difference is not worth a decision.</summary>
    private const double SmallestStep = 0.1;
    private const int LongestEvery = 365;

    /// <returns>The other interval, or null when the present one fits.</returns>
    /// <param name="present">The interval of the plan.</param>
    /// <param name="warningDays">How early the work is made. The interval cannot be shorter.</param>
    /// <param name="days">The days of the period.</param>
    /// <param name="failures">The failures in it.</param>
    public static PlanInterval? Propose(PlanInterval present, int warningDays, double days, int failures)
    {
        if (days < MinimumDays || failures < MinimumFailures)
        {
            throw new ArgumentOutOfRangeException(nameof(failures), "There is too little data for a proposal.");
        }

        var wanted = Math.Clamp(
            days / failures * ShareOfTime, present.Days / LargestStep,
            Math.Min(present.Days * LargestStep, LongestEvery));
        var every = Math.Max(Math.Max(1, warningDays), (int)Math.Floor(wanted));
        if (Math.Abs(every - present.Days) < present.Days * SmallestStep)
        {
            return null;
        }

        // Whole weeks or months stay readable. Otherwise the proposal counts days.
        var units = every / new PlanInterval(present.Unit, 1).Days;
        var whole = (int)Math.Round(units);
        return whole >= 1 && Math.Abs(units - whole) < SmallestStep && present.Unit.ShortestDays(whole) >= warningDays
            ? new PlanInterval(present.Unit, whole)
            : new PlanInterval(RecurrenceUnit.Day, every);
    }

    /// <summary>What comes with each maintenance grows when it comes more often.</summary>
    public static double WithEachMaintenance(double present, PlanInterval from, PlanInterval to) =>
        present * from.Days / to.Days;

    /// <summary>
    /// What comes with failures is taken to grow with the time between two maintenances. It is an assumption, and the
    /// answer names the method for it.
    /// </summary>
    public static double WithEachFailure(double present, PlanInterval from, PlanInterval to) =>
        present * to.Days / from.Days;
}
