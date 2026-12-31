using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>One period as the rule of the obligation gives it, whether or not somebody has recorded it.</summary>
/// <param name="FirstDay">The first day at the site. It names the period.</param>
/// <param name="LastDay">The last day at the site.</param>
/// <param name="DueAt">From this moment on the record is late.</param>
internal sealed record EnvironmentSpan(DateOnly FirstDay, DateOnly LastDay, DateTimeOffset DueAt);

/// <summary>
/// The one place that counts the periods of an obligation. Lists, totals and exports count from here, so a period without a
/// record is never left out.
/// </summary>
internal static class EnvironmentSchedule
{
    /// <summary>The periods in their order. It ends with the last one that the obligation asks for, or never.</summary>
    public static IEnumerable<EnvironmentSpan> Spans(this EnvironmentObligation obligation, TimeZoneInfo zone)
    {
        for (var step = 0; ; step++)
        {
            var first = obligation.PeriodUnit.After(obligation.StartsOn, obligation.PeriodEvery, step);
            if (first > obligation.EndsOn)
            {
                yield break;
            }

            // Counted from the same first day each time, so the periods have no gap after a short month.
            var last = obligation.PeriodUnit.After(obligation.StartsOn, obligation.PeriodEvery, step + 1).AddDays(-1);
            yield return new EnvironmentSpan(
                first, last, WorkingTime.ToUtc(last.AddDays(obligation.GraceDays + 1), minute: 0, zone));
        }
    }

    /// <summary>Those that have begun.</summary>
    public static IEnumerable<EnvironmentSpan> SpansUntil(
        this EnvironmentObligation obligation, TimeZoneInfo zone, DateTimeOffset now)
    {
        var today = zone.DayOf(now);
        return obligation.Spans(zone).TakeWhile(span => span.FirstDay <= today);
    }

    /// <summary>
    /// What the obligation still asks of a document: a renewal, unless the obligation ends with the document or before it.
    /// </summary>
    public static bool NeedsRenewal(this EnvironmentObligation obligation, EnvironmentDocument document) =>
        document.ValidUntil is { } last && !(obligation.EndsOn <= last);
}
