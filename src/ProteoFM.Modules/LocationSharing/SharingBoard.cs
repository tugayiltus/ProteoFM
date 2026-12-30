using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.LocationSharing;

/// <param name="IsOld">Nothing newer has come for some time, so the person may be elsewhere.</param>
/// <param name="IsInaccurate">The device did not know the place well.</param>
public sealed record LivePoint(
    double Latitude, double Longitude, double AccuracyMeters, DateTimeOffset MeasuredAt, bool IsOld, bool IsInaccurate);

/// <param name="EndsAt">When it ends by itself at the latest.</param>
/// <param name="Point">Empty during a break, and until the first position after the start or the break.</param>
public sealed record LivePerson(
    Guid SessionId, PersonItem Person, bool IsPaused, DateTimeOffset EndsAt, LivePoint? Point);

/// <param name="IsCollecting">False when the organization has decided to collect nothing.</param>
/// <param name="People">Only those who share now. That somebody is missing here says nothing about the person.</param>
public sealed record LiveBoard(
    bool IsCollecting, int? SamplingSeconds, DateTimeOffset At, IReadOnlyList<LivePerson> People);

/// <summary>Shows a site the people who share their position now, and notes for them who has looked.</summary>
public sealed class SharingBoard(
    ProteoDbContext context, OrganizationAccess access, SharingFactReader facts, PersonDirectory people,
    TimeProvider clock)
{
    private static readonly TimeSpan Slot = TimeSpan.FromMinutes(5);

    public Task<LiveBoard> ReadAsync(ActiveSession active, Guid facilityId, CancellationToken cancellationToken) =>
        ExecuteAsync(active, facilityId, async (policy, token) =>
        {
            var now = clock.GetUtcNow();
            var found = await FindAsync(facilityId, policy, now, token);
            await NoteLookAsync(active, [.. found.Select(row => row.Session.Id)], now, token);
            var names = await people.ReadAsync([.. found.Select(row => row.Session.MembershipId)], token);
            var shown = names.Join(
                found, person => person.Id, row => row.Session.MembershipId,
                (person, row) => new LivePerson(
                    row.Session.Id, person, row.Session.PausedAt is not null, row.Session.EndsAt,
                    row.Point is { } point ? Describe(point, policy.Terms!.SamplingSeconds, now) : null));
            return new LiveBoard(policy.Terms is not null, policy.Terms?.SamplingSeconds, now, [.. shown]);
        }, cancellationToken);

    /// <summary>
    /// What an open map would show, without any position. It notes no look, because nobody sees anything of a person by it.
    /// </summary>
    internal Task<IReadOnlyList<LiveMark>> ReadMarksAsync(
        ActiveSession active, Guid facilityId, CancellationToken cancellationToken) =>
        ExecuteAsync<IReadOnlyList<LiveMark>>(active, facilityId, async (policy, token) =>
        {
            var now = clock.GetUtcNow();
            return
            [
                .. (await FindAsync(facilityId, policy, now, token))
                    .Select(row => new LiveMark(
                        row.Session.Id, row.Session.PausedAt is not null, row.Point?.MeasuredAt,
                        row.Point is { } point
                            && SharingRules.IsOld(point.MeasuredAt, now, policy.Terms!.SamplingSeconds)))
                    .OrderBy(row => row.SessionId),
            ];
        }, cancellationToken);

    private static LivePoint Describe(SharingPoint point, int samplingSeconds, DateTimeOffset now) => new(
        point.Latitude, point.Longitude, point.AccuracyMeters, point.MeasuredAt,
        SharingRules.IsOld(point.MeasuredAt, now, samplingSeconds), SharingRules.IsInaccurate(point.AccuracyMeters));

    /// <summary>Checks the right at the site, and whether the organization shows positions to people of a single site.</summary>
    private Task<T> ExecuteAsync<T>(
        ActiveSession active, Guid facilityId, Func<SharingPolicyItem, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ViewLiveLocations, async (scope, token) =>
        {
            var policy = await context.ReadSharingPolicyAsync(token);
            if (!scope.Includes(facilityId)
                || (policy.Terms?.Audience == SharingAudience.Organization && !scope.IsWholeOrganization))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            return await context.Facilities.AnyAsync(site => site.Id == facilityId, token)
                ? await work(policy, token)
                : throw new RejectedException(RejectionKind.NotFound, "not_found");
        }, cancellationToken);

    /// <summary>
    /// The sessions at the site that go on now and have the consent to the present decision, each with its last position
    /// since the start or the break.
    /// </summary>
    private async Task<List<LiveRow>> FindAsync(
        Guid facilityId, SharingPolicyItem policy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (policy.Terms is null)
        {
            return [];
        }

        var open = await context.SharingSessions.AsNoTracking()
            .Where(row => row.FacilityId == facilityId && row.EndedAt == null && row.PolicyNumber == policy.Number)
            .ToListAsync(cancellationToken);
        var ends = await facts.FindEndsAsync(open, now, cancellationToken);
        open.RemoveAll(row => ends.ContainsKey(row.Id));
        var moving = open.Where(row => row.PausedAt is null).Select(row => row.Id).ToList();
        var last = await context.SharingSessions.Where(row => moving.Contains(row.Id))
            .Select(row => context.SharingPoints
                .Where(point => point.SessionId == row.Id && point.MeasuredAt >= row.ActiveSince && point.KeepUntil > now)
                .OrderByDescending(point => point.MeasuredAt).FirstOrDefault())
            .ToListAsync(cancellationToken);
        var points = last.OfType<SharingPoint>().ToDictionary(point => point.SessionId);
        return [.. open.Select(row => new LiveRow(row, points.GetValueOrDefault(row.Id)))];
    }

    /// <summary>In the transaction of the answer, so nobody sees a person without the note.</summary>
    private async Task NoteLookAsync(
        ActiveSession active, Guid[] sessions, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (sessions.Length == 0)
        {
            return;
        }

        var slot = new DateTimeOffset(now.UtcTicks - (now.UtcTicks % Slot.Ticks), TimeSpan.Zero);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO org.sharing_looks (tenant_id, session_id, viewer_id, slot_start, first_at, last_at, count)
            SELECT session.tenant_id, session.id, viewer.id, {slot}, {now}, {now}, 1
            FROM org.sharing_sessions session
            JOIN identity.memberships viewer
                ON viewer.tenant_id = session.tenant_id AND viewer.user_id = {active.UserId}
            WHERE session.tenant_id = {active.TenantId} AND session.id = ANY ({sessions})
                AND session.membership_id <> viewer.id
            ORDER BY session.id
            ON CONFLICT (tenant_id, session_id, viewer_id, slot_start)
            DO UPDATE SET last_at = excluded.last_at, count = sharing_looks.count + 1
            """, cancellationToken);
    }

    private sealed record LiveRow(SharingSession Session, SharingPoint? Point);
}

/// <summary>What makes an open map read again. A position that gets old is one of these things.</summary>
internal sealed record LiveMark(Guid SessionId, bool IsPaused, DateTimeOffset? MeasuredAt, bool IsOld);
