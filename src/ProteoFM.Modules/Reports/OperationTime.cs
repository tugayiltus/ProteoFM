namespace ProteoFM.Modules.Reports;

/// <summary>One finished entry of net time.</summary>
public readonly record struct OperationSpan(
    Guid WorkOrderId, Guid UserId, DateTimeOffset StartedAt, DateTimeOffset EndedAt, int Minutes);

/// <summary>The three times of one work, which are never mixed.</summary>
/// <param name="Labour">The minutes of everybody added up.</param>
/// <param name="Elapsed">From the first start to the last end. Two people at the same moment count once.</param>
/// <param name="Waiting">The part of the elapsed time in which nobody worked.</param>
public sealed record OperationTime(int Labour, int Elapsed, int Waiting)
{
    private const int MinutesInHour = 60;
    private const int RateDigits = 2;

    /// <returns>Null without any time.</returns>
    public static OperationTime? Of(IReadOnlyCollection<OperationSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        if (spans.Count == 0)
        {
            return null;
        }

        var ordered = spans.OrderBy(span => span.StartedAt).ToList();
        var end = ordered[0].StartedAt;
        var waiting = TimeSpan.Zero;
        foreach (var span in ordered)
        {
            if (span.StartedAt > end)
            {
                waiting += span.StartedAt - end;
            }

            end = span.EndedAt > end ? span.EndedAt : end;
        }

        return new OperationTime(
            spans.Sum(span => span.Minutes), Minutes(end - ordered[0].StartedAt), Minutes(waiting));
    }

    /// <returns>The middle value, or the mean of the two in the middle. Null without values.</returns>
    public static decimal? Median(IReadOnlyCollection<decimal> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count == 0)
        {
            return null;
        }

        var ordered = values.Order().ToList();
        var middle = ordered.Count / 2;
        return ordered.Count % 2 == 1 ? ordered[middle] : (ordered[middle - 1] + ordered[middle]) / 2;
    }

    /// <returns>How many works were finished in one hour of labour. Null without time, because that is not zero.</returns>
    public static decimal? Rate(int works, int minutes) =>
        minutes <= 0 ? null : Math.Round((decimal)works * MinutesInHour / minutes, RateDigits, MidpointRounding.AwayFromZero);

    private static int Minutes(TimeSpan time) => (int)Math.Round(time.TotalMinutes, MidpointRounding.AwayFromZero);
}
