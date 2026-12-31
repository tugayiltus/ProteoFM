using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.LocationSharing;

/// <param name="On">The day on which the shift starts.</param>
internal sealed record RunningShift(SharingShift Item, DateOnly On);

/// <summary>Finds the shifts in which a person works at this moment.</summary>
public sealed class SharingShiftReader(ProteoDbContext context, AssignmentRules assignments)
{
    /// <returns>Nothing during an absence.</returns>
    internal async Task<List<RunningShift>> ReadRunningAsync(
        Guid memberId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.Absences.AnyAsync(
            row => row.MembershipId == memberId && row.StartsAt <= now && row.EndsAt > now, cancellationToken)
            || await context.OutsideAvailabilities.Where(OutsidePlan.IsAway).AnyAsync(
                row => row.MembershipId == memberId && row.StartsAt <= now && row.EndsAt > now, cancellationToken))
        {
            return [];
        }

        var plans = await context.Shifts.AsNoTracking()
            .Where(shift => shift.IsActive && context.ShiftMembers.Any(
                row => row.ShiftId == shift.Id && row.MembershipId == memberId))
            .Join(
                context.Facilities, shift => shift.FacilityId, site => site.Id,
                (shift, site) => new { Shift = shift, site.Name, site.TimeZone })
            .ToListAsync(cancellationToken);
        var running = new List<RunningShift>();
        foreach (var plan in plans)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(plan.TimeZone);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

            // The night shift of yesterday may still go on.
            var occurrence = ShiftTimes.Between(plan.Shift, today.AddDays(-1), today, zone)
                .FirstOrDefault(row => row.Time.StartsAt <= now && now < row.Time.EndsAt);
            if (occurrence is not null && await assignments.TechniciansOf(plan.Shift.FacilityId, default)
                .AnyAsync(member => member.Id == memberId, cancellationToken))
            {
                running.Add(new RunningShift(
                    new SharingShift(
                        plan.Shift.Id, plan.Shift.Name, plan.Shift.FacilityId, plan.Name, occurrence.Time.StartsAt,
                        occurrence.Time.EndsAt),
                    occurrence.On));
            }
        }

        return [.. running.OrderBy(row => row.Item.EndsAt).ThenBy(row => row.Item.ShiftId)];
    }
}
