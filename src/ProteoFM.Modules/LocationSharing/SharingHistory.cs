using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.LocationSharing;

/// <param name="EndedAt">Empty while the session goes on, and for a moment after it is over.</param>
/// <param name="PointCount">The positions that are still kept.</param>
public sealed record SharingSessionItem(
    Guid Id, string ShiftName, string FacilityName, DateTimeOffset StartedAt, DateTimeOffset? EndedAt,
    SharingEndReason? EndReason, int PolicyNumber, int PointCount);

/// <param name="IsOld">It came long after its measurement.</param>
/// <param name="IsInaccurate">The device did not know the place well.</param>
public sealed record SharingPointItem(
    double Latitude, double Longitude, double AccuracyMeters, DateTimeOffset MeasuredAt, DateTimeOffset ReceivedAt,
    DateTimeOffset KeepUntil, bool IsOld, bool IsInaccurate);

/// <param name="FirstAt">The first look within these minutes.</param>
/// <param name="Count">How often the person has looked within these minutes.</param>
public sealed record SharingLookItem(
    Guid SessionId, PersonItem Viewer, DateTimeOffset FirstAt, DateTimeOffset LastAt, int Count);

/// <summary>Shows a person what the organization holds about the own positions. Nobody else can read a whole track.</summary>
public sealed class SharingHistory(ProteoDbContext context, OrganizationAccess access, PersonDirectory people)
{
    public Task<Page<SharingSessionItem>> ListSessionsAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var rows = OwnSessions(active);
            return new Page<SharingSessionItem>(
                await rows.OrderByDescending(row => row.StartedAt).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size)
                    .Select(row => new SharingSessionItem(
                        row.Id,
                        context.Shifts.Where(shift => shift.Id == row.ShiftId).Select(shift => shift.Name).Single(),
                        context.Facilities.Where(site => site.Id == row.FacilityId).Select(site => site.Name).Single(),
                        row.StartedAt, row.EndedAt, row.EndReason, row.PolicyNumber,
                        context.SharingPoints.Count(point => point.SessionId == row.Id)))
                    .ToListAsync(token),
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<Page<SharingPointItem>> ListPointsAsync(
        ActiveSession active, Guid sessionId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var policy = await OwnSessions(active).Where(row => row.Id == sessionId)
                .Select(row => new
                {
                    // The sampling that the person agreed to. A decision without terms has no consent.
                    Sampling = context.SharingPolicies.Where(item => item.Number == row.PolicyNumber)
                        .Select(item => item.SamplingSeconds!.Value).Single(),
                }).SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            var rows = context.SharingPoints.AsNoTracking().Where(row => row.SessionId == sessionId);
            var found = await rows.OrderBy(row => row.MeasuredAt).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<SharingPointItem>(
                [
                    .. found.Select(row => new SharingPointItem(
                        row.Latitude, row.Longitude, row.AccuracyMeters, row.MeasuredAt, row.ReceivedAt, row.KeepUntil,
                        SharingRules.IsOld(row.MeasuredAt, row.ReceivedAt, policy.Sampling),
                        SharingRules.IsInaccurate(row.AccuracyMeters))),
                ],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Who has looked at the own positions, the last look first.</summary>
    public Task<Page<SharingLookItem>> ListLooksAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var own = OwnSessions(active);
            var rows = context.SharingLooks.AsNoTracking().Where(row => own.Any(session => session.Id == row.SessionId));
            var found = await rows.OrderByDescending(row => row.LastAt).ThenBy(row => row.SessionId)
                .ThenBy(row => row.ViewerId).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var names = (await people.ReadAsync([.. found.Select(row => row.ViewerId).Distinct()], token))
                .ToDictionary(person => person.Id);
            return new Page<SharingLookItem>(
                [
                    .. found.Select(row => new SharingLookItem(
                        row.SessionId, names[row.ViewerId], row.FirstAt, row.LastAt, row.Count)),
                ],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    private IQueryable<SharingSession> OwnSessions(ActiveSession active) => context.SharingSessions.Where(
        row => context.Memberships.Any(member => member.Id == row.MembershipId && member.UserId == active.UserId));
}
