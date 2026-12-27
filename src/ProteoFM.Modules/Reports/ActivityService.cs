using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>The kind of record that an activity belongs to.</summary>
public enum ActivitySubject
{
    WorkOrder,
    Asset,
}

/// <param name="ActorId">The membership of the person who did it.</param>
/// <param name="Period">Only what happened on these days of the site.</param>
public sealed record ActivityFilter(Guid? ActorId = null, Guid? FacilityId = null, WorkPeriod? Period = null);

/// <param name="Action">What happened, for example `work_order.closed`.</param>
/// <param name="SubjectId">The work or the asset, which this person may open.</param>
/// <param name="Label">The number of the work or the code of the asset.</param>
/// <param name="TimeZone">The time zone of the facility, in which the time is shown.</param>
/// <param name="ActorName">Null when the system did it, or a person who is not a member any more.</param>
/// <param name="IsSample">True for work or an asset that came with the samples of a trial.</param>
public sealed record ActivityItem(
    Guid Id, string Action, ActivitySubject Subject, Guid SubjectId, string Label, string Title, Guid FacilityId,
    string TimeZone, string? ActorName, DateTimeOffset OccurredAt, bool IsSample);

/// <summary>What happened to the work and the assets that a person may open. It shows nothing beyond their details.</summary>
public sealed class ActivityService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, AssetReader assets,
    WorkMeasures measures)
{
    public Task<Page<ActivityItem>> ListAsync(
        ActiveSession active, ActivityFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (!CanRead(grants))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var rows = await QueryAsync(grants, active.UserId, filter, token);
            return new Page<ActivityItem>(
                await ReadAsync(rows, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    internal static bool CanRead(IReadOnlyCollection<AccessGrant> grants) =>
        AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null
        || AccessRules.ScopeOf(grants, Permission.ViewAssets) is not null;

    internal async Task<IReadOnlyList<ActivityItem>> ReadLatestAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid? facilityId, int count,
        CancellationToken cancellationToken) =>
        await ReadAsync(
            await QueryAsync(grants, userId, new ActivityFilter(FacilityId: facilityId), cancellationToken), 0, count,
            cancellationToken);

    private async Task<IQueryable<AuditEvent>> QueryAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, ActivityFilter filter, CancellationToken cancellationToken)
    {
        var seenWork = AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is null
            ? context.WorkOrders.Where(row => false)
            : works.Visible(grants, userId);
        var seenAssets = AccessRules.ScopeOf(grants, Permission.ViewAssets) is { } scope
            ? assets.Within(scope)
            : context.Assets.Where(row => false);
        seenWork = seenWork.Where(row => filter.FacilityId == null || row.FacilityId == filter.FacilityId);
        seenAssets = seenAssets.Where(row => filter.FacilityId == null || row.FacilityId == filter.FacilityId);
        var events = context.AuditEvents.AsNoTracking()
            .Where(row => filter.ActorId == null || context.Memberships.Any(member =>
                member.Id == filter.ActorId && member.UserId == row.ActorUserId));
        if (filter.Period is not { } period)
        {
            return events.Where(row =>
                (row.SubjectType == WorkOrder.Subject && seenWork.Any(found => found.Id == row.SubjectId))
                || (row.SubjectType == AssetReader.Subject && seenAssets.Any(found => found.Id == row.SubjectId)));
        }

        var windows = await measures.WindowsAsync(period, cancellationToken);
        var work = from row in seenWork
                   join window in windows on row.FacilityId equals window.FacilityId
                   select new { row.Id, window.StartAt, window.EndAt };
        var things = from row in seenAssets
                     join window in windows on row.FacilityId equals window.FacilityId
                     select new { row.Id, window.StartAt, window.EndAt };
        return events.Where(row =>
            (row.SubjectType == WorkOrder.Subject && work.Any(found => found.Id == row.SubjectId
                && row.OccurredAt >= found.StartAt && row.OccurredAt < found.EndAt))
            || (row.SubjectType == AssetReader.Subject && things.Any(found => found.Id == row.SubjectId
                && row.OccurredAt >= found.StartAt && row.OccurredAt < found.EndAt)));
    }

    private async Task<IReadOnlyList<ActivityItem>> ReadAsync(
        IQueryable<AuditEvent> rows, int offset, int count, CancellationToken cancellationToken)
    {
        var found = await rows.OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id)
            .Skip(offset).Take(count)
            .Select(row => new
            {
                row.Id,
                row.Action,
                row.SubjectId,
                row.OccurredAt,
                ActorName = context.MemberProfiles.Where(profile => profile.UserId == row.ActorUserId)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var ids = found.Select(row => row.SubjectId).Distinct().ToArray();
        var subjects = (await context.WorkOrders.AsNoTracking().Where(row => ids.Contains(row.Id))
                .ToListAsync(cancellationToken))
            .Select(row => new Found(
                ActivitySubject.WorkOrder, row.Id, row.Number, row.Title, row.FacilityId, row.SampleSetId != null))
            .Concat((await context.Assets.AsNoTracking().Where(row => ids.Contains(row.Id))
                    .ToListAsync(cancellationToken))
                .Select(row => new Found(
                    ActivitySubject.Asset, row.Id, row.Code, row.Name, row.FacilityId, row.SampleSetId != null)))
            .ToDictionary(row => row.Id);
        var zones = await context.Facilities.ToDictionaryAsync(
            row => row.Id, row => row.TimeZone, cancellationToken);
        return
        [
            .. found.Select(row =>
            {
                var subject = subjects[row.SubjectId];
                return new ActivityItem(
                    row.Id, row.Action, subject.Subject, subject.Id, subject.Label, subject.Title, subject.FacilityId,
                    zones[subject.FacilityId], row.ActorName, row.OccurredAt, subject.IsSample);
            }),
        ];
    }

    private sealed record Found(
        ActivitySubject Subject, Guid Id, string Label, string Title, Guid FacilityId, bool IsSample);
}
