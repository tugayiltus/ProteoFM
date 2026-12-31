using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>
/// What the entries of outside systems do to the plan (ADR-0081). An entry that nobody has decided about takes time or a
/// proof away and never gives one, so the assistant does not rely on it.
/// </summary>
public static class OutsidePlan
{
    /// <summary>The periods in which people are away by the word of an outside system.</summary>
    public static readonly Expression<Func<OutsideAvailability, bool>> IsAway =
        row => row.State == OutsideState.Away && row.Review != OutsideReview.Ignored;

    /// <summary>
    /// When a proof counts. Without a word from outside, our own days count. With one, a day needs both, or an entry from
    /// outside that a planner accepted.
    /// </summary>
    /// <param name="own">The days of our own proofs.</param>
    /// <param name="outside">The entries for the same person and skill.</param>
    /// <param name="slotOf">The days of an entry as points in time.</param>
    public static IReadOnlyList<TimeSlot> Merge(
        IReadOnlyList<TimeSlot> own, IEnumerable<OutsideCertificate> outside, Func<OutsideCertificate, TimeSlot> slotOf)
    {
        ArgumentNullException.ThrowIfNull(own);
        var counting = outside.Where(row => row.Review is not OutsideReview.Ignored).ToList();
        if (counting.Count == 0)
        {
            return own;
        }

        var valid = counting.FindAll(row => !row.IsWithdrawn);
        return
        [
            .. valid.Select(slotOf).SelectMany(slot => own.Where(slot.Overlaps).Select(slot.Common)),
            .. valid.Where(row => row.Review is OutsideReview.Accepted).Select(slotOf),
        ];
    }
}

/// <summary>Compares an entry of an outside system with our own plan. It only reads.</summary>
public sealed class OutsideComparison(ProteoDbContext context, LeavePlanners planners, TimeProvider clock)
{
    internal async Task<OutsideConflictReason?> CompareAsync(
        OutsideAvailability entry, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (entry.State is OutsideState.Withdrawn || entry.EndsAt <= now)
        {
            return null;
        }

        var period = new TimeSlot(entry.StartsAt > now ? entry.StartsAt : now, entry.EndsAt);
        var absences = (await context.Absences.AsNoTracking()
            .Where(row => row.MembershipId == entry.MembershipId && row.EndsAt > period.StartsAt && row.StartsAt < period.EndsAt)
            .ToListAsync(cancellationToken)).ConvertAll(row => new TimeSlot(row.StartsAt, row.EndsAt));
        if (entry.State is OutsideState.Available && absences.Count > 0)
        {
            return OutsideConflictReason.Leave;
        }

        foreach (var leave in await context.LeaveRequests.AsNoTracking()
            .Where(row => row.MembershipId == entry.MembershipId && row.Status == LeaveStatus.Waiting)
            .ToListAsync(cancellationToken))
        {
            if (period.Overlaps(await planners.PeriodOfAsync(
                entry.MembershipId, leave.FirstDay, leave.LastDay, cancellationToken)))
            {
                return OutsideConflictReason.LeaveRequest;
            }
        }

        return entry.State is OutsideState.Away && await WorksInAsync(entry.MembershipId, period, absences, cancellationToken)
            ? OutsideConflictReason.Shift
            : null;
    }

    internal async Task<OutsideConflictReason?> CompareAsync(
        OutsideCertificate entry, CancellationToken cancellationToken)
    {
        // A skill that needs no proof is not checked, so nothing can get in its way.
        if (!await context.Skills.AnyAsync(
            row => row.Id == entry.SkillId && row.IsActive && row.NeedsQualification, cancellationToken))
        {
            return null;
        }

        var own = await context.Qualifications.AsNoTracking()
            .Where(row => row.MembershipId == entry.MembershipId && row.SkillId == entry.SkillId)
            .ToListAsync(cancellationToken);
        var others = await context.OutsideCertificates.AsNoTracking()
            .Where(row => row.MembershipId == entry.MembershipId && row.SkillId == entry.SkillId && row.Id != entry.Id
                && row.Review != OutsideReview.Ignored && !row.IsWithdrawn)
            .ToListAsync(cancellationToken);
        // The comparison is about days. The time zone of a site only counts when work is planned there.
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var coming = PersonRulesReader.SlotOf(today, null, TimeZoneInfo.Utc);
        var outside = entry.IsWithdrawn ? others : [.. others, entry];
        var ownGaps = ShiftTimes.Free(
            coming, own.Select(row => PersonRulesReader.SlotOf(row.ValidFrom, row.ValidUntil, TimeZoneInfo.Utc)));
        var outsideGaps = ShiftTimes.Free(
            coming, outside.Select(row => PersonRulesReader.SlotOf(row.ValidFrom, row.ValidUntil, TimeZoneInfo.Utc)));
        return ownGaps.SequenceEqual(outsideGaps) ? null : OutsideConflictReason.Qualification;
    }

    /// <summary>Whether the person has a shift in the period that no absence covers.</summary>
    private async Task<bool> WorksInAsync(
        Guid membershipId, TimeSlot period, List<TimeSlot> absences, CancellationToken cancellationToken)
    {
        var shifts = await context.Shifts.AsNoTracking()
            .Where(row => row.IsActive && context.ShiftMembers.Any(
                member => member.ShiftId == row.Id && member.MembershipId == membershipId))
            .Join(context.Facilities, row => row.FacilityId, site => site.Id, (row, site) => new { Shift = row, site.TimeZone })
            .ToListAsync(cancellationToken);
        // One more day on each side, for every time zone and for the night shift of the day before.
        var first = DateOnly.FromDateTime(period.StartsAt.UtcDateTime).AddDays(-2);
        var last = DateOnly.FromDateTime(period.EndsAt.UtcDateTime).AddDays(1);
        return shifts.Exists(row => ShiftTimes
            .Between(row.Shift, first, last, TimeZoneInfo.FindSystemTimeZoneById(row.TimeZone))
            .SelectMany(shift => ShiftTimes.Free(shift.Time, absences)).Any(period.Overlaps));
    }
}
