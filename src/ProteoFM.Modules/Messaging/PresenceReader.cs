using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Messaging;

public enum Duty
{
    /// <summary>The person belongs to no shift, so nobody can tell.</summary>
    Unknown,

    OnDuty,
    OffDuty,
}

/// <summary>Somebody in a conversation.</summary>
/// <param name="Id">The membership.</param>
/// <param name="IsOnline">Whether a live connection was open just now. It says nothing about the duty.</param>
/// <param name="LastSeenAt">The last sign of a live connection. Empty for somebody who never had one.</param>
/// <param name="Duty">What the shifts and absences say. It says nothing about the connection.</param>
public sealed record ConversationPerson(Guid Id, string Name, bool IsOnline, DateTimeOffset? LastSeenAt, Duty Duty);

/// <summary>Tells who is connected and who is on duty. The two come from different records and stay apart.</summary>
public sealed class PresenceReader(
    ProteoDbContext context, OrganizationAccess access, WorkOrderAccess people, TimeProvider clock)
{
    /// <summary>
    /// How long a person counts as connected after the last sign of a live connection. It is longer than the time between
    /// two signs, so one that is late changes nothing.
    /// </summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(90);

    public Task<Page<ConversationPerson>> ListAsync(
        ActiveSession active, Guid conversationId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var conversation = await context.FindConversationAsync(active.UserId, conversationId, token);
            var found = await people.ListAsync(
                context.MembersOf(conversation), search: null, page, active.Language, token);
            List<Guid> ids = [.. found.Items.Select(person => person.Id)];
            var now = clock.GetUtcNow();
            var oldest = now - Lifetime;
            var signs = await context.Memberships.Where(member => ids.Contains(member.Id))
                .Join(
                    context.Presences, member => member.UserId, row => row.UserId,
                    (member, row) => new { member.Id, row.LastSeenAt })
                .ToDictionaryAsync(row => row.Id, row => (DateTimeOffset?)row.LastSeenAt, token);
            var duties = await ReadDutiesAsync(ids, now, token);
            return new Page<ConversationPerson>(
                [
                    .. found.Items.Select(person => new ConversationPerson(
                        person.Id, person.Name, signs.GetValueOrDefault(person.Id) > oldest, signs.GetValueOrDefault(person.Id),
                        duties.GetValueOrDefault(person.Id))),
                ],
                found.Total);
        }, cancellationToken);
    }

    private async Task<Dictionary<Guid, Duty>> ReadDutiesAsync(
        List<Guid> ids, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var plans = await context.ShiftMembers.Where(row => ids.Contains(row.MembershipId))
            .Join(
                context.Shifts.Where(shift => shift.IsActive), row => row.ShiftId, shift => shift.Id,
                (row, shift) => new { row.MembershipId, Shift = shift })
            .Join(
                context.Facilities, row => row.Shift.FacilityId, facility => facility.Id,
                (row, facility) => new { row.MembershipId, row.Shift, facility.TimeZone })
            .AsNoTracking().ToListAsync(cancellationToken);
        var absent = await context.Absences
            .Where(row => ids.Contains(row.MembershipId) && row.StartsAt <= now && row.EndsAt > now)
            .Select(row => row.MembershipId)
            .Union(context.OutsideAvailabilities.Where(OutsidePlan.IsAway)
                .Where(row => ids.Contains(row.MembershipId) && row.StartsAt <= now && row.EndsAt > now)
                .Select(row => row.MembershipId))
            .ToListAsync(cancellationToken);
        var duties = plans.GroupBy(row => row.MembershipId).ToDictionary(
            person => person.Key,
            person => person.Any(row => IsRunning(row.Shift, TimeZoneInfo.FindSystemTimeZoneById(row.TimeZone), now))
                ? Duty.OnDuty : Duty.OffDuty);

        // It is not said that the person is away, only that they are not on duty.
        foreach (var person in absent)
        {
            duties[person] = Duty.OffDuty;
        }

        return duties;
    }

    private static bool IsRunning(Shift shift, TimeZoneInfo zone, DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

        // The night shift of yesterday may still go on.
        return ShiftTimes.Between(shift, today.AddDays(-1), today, zone)
            .Any(row => row.Time.StartsAt <= now && now < row.Time.EndsAt);
    }
}
