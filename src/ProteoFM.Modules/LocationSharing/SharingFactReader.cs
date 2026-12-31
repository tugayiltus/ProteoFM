using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.LocationSharing;

/// <summary>Reads for people who share positions whether they still may.</summary>
public sealed class SharingFactReader(
    ProteoDbContext context, AssignmentRules assignments, IOptions<SessionOptions> limits)
{
    /// <returns>The end of each session that is over. A session that goes on is missing.</returns>
    internal async Task<Dictionary<Guid, SharingEnd>> FindEndsAsync(
        IReadOnlyCollection<SharingSession> sessions, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (sessions.Count == 0)
        {
            return [];
        }

        var technicians = new HashSet<(Guid Site, Guid Member)>();
        foreach (var site in sessions.GroupBy(row => row.FacilityId))
        {
            var members = site.Select(row => row.MembershipId).ToList();
            technicians.UnionWith((await assignments.TechniciansOf(site.Key, default)
                .Where(member => members.Contains(member.Id)).Select(member => member.Id)
                .ToListAsync(cancellationToken)).Select(member => (site.Key, member)));
        }

        var signIns = await ReadSignInsAsync(sessions, cancellationToken);
        var absences = await ReadAbsencesAsync(sessions, now, cancellationToken);
        var shifts = await ReadShiftEndsAsync(sessions, cancellationToken);
        var oldest = sessions.Min(row => row.PolicyNumber);
        var withdrawals = await context.SharingPolicies.AsNoTracking()
            .Where(row => row.Number > oldest && row.Purpose == null).OrderBy(row => row.Number)
            .Select(row => new { row.Number, row.DecidedAt }).ToListAsync(cancellationToken);
        var ends = new Dictionary<Guid, SharingEnd>();
        foreach (var session in sessions)
        {
            var facts = new SharingFacts(
                technicians.Contains((session.FacilityId, session.MembershipId)),
                signIns.TryGetValue(session.SignInId, out var until) ? until : null,
                absences[session.MembershipId].Where(row => row.EndsAt > session.StartedAt)
                    .Select(row => (DateTimeOffset?)row.StartsAt).Min(),
                shifts.TryGetValue(session.Id, out var end) ? end : null,
                withdrawals.Find(row => row.Number > session.PolicyNumber)?.DecidedAt);
            if (SharingRules.FindEnd(session, facts, now) is { } over)
            {
                ends.Add(session.Id, over);
            }
        }

        return ends;
    }

    private async Task<Dictionary<Guid, DateTimeOffset>> ReadSignInsAsync(
        IReadOnlyCollection<SharingSession> sessions, CancellationToken cancellationToken)
    {
        var ids = sessions.Select(row => row.SignInId).ToList();
        var rows = await context.Sessions.Where(row => ids.Contains(row.Id))
            .Select(row => new { row.Id, row.ExpiresAt, row.LastSeenAt }).ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.Id, row =>
        {
            var idle = row.LastSeenAt + limits.Value.Idle;
            return idle < row.ExpiresAt ? idle : row.ExpiresAt;
        });
    }

    private async Task<ILookup<Guid, TimeSlot>> ReadAbsencesAsync(
        IReadOnlyCollection<SharingSession> sessions, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var members = sessions.Select(row => row.MembershipId).ToList();
        var since = sessions.Min(row => row.StartedAt);
        var own = await context.Absences
            .Where(row => members.Contains(row.MembershipId) && row.StartsAt <= now && row.EndsAt > since)
            .Select(row => new { row.MembershipId, row.StartsAt, row.EndsAt }).ToListAsync(cancellationToken);
        var outside = await context.OutsideAvailabilities.Where(OutsidePlan.IsAway)
            .Where(row => members.Contains(row.MembershipId) && row.StartsAt <= now && row.EndsAt > since)
            .Select(row => new { row.MembershipId, row.StartsAt, row.EndsAt }).ToListAsync(cancellationToken);
        return own.Concat(outside).ToLookup(row => row.MembershipId, row => new TimeSlot(row.StartsAt, row.EndsAt));
    }

    /// <summary>The end of the shift that each session belongs to, as it is planned now.</summary>
    private async Task<Dictionary<Guid, DateTimeOffset>> ReadShiftEndsAsync(
        IReadOnlyCollection<SharingSession> sessions, CancellationToken cancellationToken)
    {
        var ids = sessions.Select(row => row.ShiftId).ToList();
        var sites = sessions.Select(row => row.FacilityId).ToList();
        var shifts = await context.Shifts.AsNoTracking().Where(row => ids.Contains(row.Id) && row.IsActive)
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var zones = await context.Facilities.Where(row => sites.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.TimeZone, cancellationToken);
        var members = (await context.ShiftMembers.Where(row => ids.Contains(row.ShiftId))
            .Select(row => new { row.ShiftId, row.MembershipId }).ToListAsync(cancellationToken))
            .Select(row => (row.ShiftId, row.MembershipId)).ToHashSet();
        var ends = new Dictionary<Guid, DateTimeOffset>();
        foreach (var session in sessions.Where(row => members.Contains((row.ShiftId, row.MembershipId))))
        {
            if (shifts.TryGetValue(session.ShiftId, out var shift)
                && ShiftTimes.Between(
                    shift, session.ShiftOn, session.ShiftOn,
                    TimeZoneInfo.FindSystemTimeZoneById(zones[session.FacilityId])).SingleOrDefault() is { } occurrence)
            {
                ends.Add(session.Id, occurrence.Time.EndsAt);
            }
        }

        return ends;
    }
}
