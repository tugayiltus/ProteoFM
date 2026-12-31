using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Findings;

/// <summary>Reads findings. What a person sees is decided in <see cref="Visible"/> and nowhere else.</summary>
public sealed class FindingReader(
    ProteoDbContext context, OrganizationAccess access, InspectionReader inspections, LocationReader locations,
    PersonDirectory people, WorkOrderReader workOrders, TimeProvider clock)
{
    public Task<FindingDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
                await DescribeAsync(await FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);
    }

    /// <summary>The newest first.</summary>
    public Task<Page<FindingItem>> ListAsync(
        ActiveSession active, FindingFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = Matching(Visible(grants, active.UserId), filter, active.UserId).AsNoTracking();
            var total = await rows.CountAsync(token);
            var found = await rows.OrderByDescending(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<FindingItem>(await ToItemsAsync(found, grants, active.UserId, token), total);
        }, cancellationToken);
    }

    /// <summary>What happened to a finding, the latest first.</summary>
    public Task<Page<FindingHistoryItem>> ReadHistoryAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var finding = await FindAsync(grants, active.UserId, id, token);
            var rows = context.AuditEvents.AsNoTracking()
                .Where(row => row.SubjectType == Finding.Subject && row.SubjectId == finding.Id);
            var found = await rows.OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new
                {
                    row.Id,
                    row.Action,
                    ActorName = context.MemberProfiles.Where(profile => profile.UserId == row.ActorUserId)
                        .Select(profile => profile.DisplayName).FirstOrDefault(),
                    row.OccurredAt,
                    row.Details,
                })
                .ToListAsync(token);
            var moves = found.ToDictionary(row => row.Id, row => AssignmentRecord.Read(row.Details));
            var names = await MemberNamesAsync(moves.Values.SelectMany(move => new[] { move.FromId, move.ToId }), token);
            return new Page<FindingHistoryItem>(
                [.. found.Select(row => new FindingHistoryItem(
                    row.Id, row.Action, row.ActorName, row.OccurredAt, NameOf(names, moves[row.Id].FromId),
                    NameOf(names, moves[row.Id].ToId)))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// All findings of the facilities that a person plans for. Elsewhere those that name them, whose corrective work they
    /// have, or that they wrote down or handed in, and those of the inspections that they see. Those of sensitive work are
    /// left out, see <see cref="SensitiveFindings"/>. A limit by work type hides the findings of hidden work too, but never a
    /// duty from its person.
    /// </summary>
    internal IQueryable<Finding> Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var seen = AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) ?? throw FindingRefusals.Forbidden();
        var planned = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders);
        var plansAll = planned is { IsWholeOrganization: true };
        var plannedIds = planned?.FacilityIds ?? [];
        var seesAll = seen.IsWholeOrganization;
        var seenIds = seen.FacilityIds ?? [];
        var mine = MembershipsOf(userId);
        var inspected = inspections.Visible(grants, userId);
        var known = context.WorkOrders.Within(context, userId);
        var duties = context.WorkOrders.WithinTypes(context, userId);
        return context.Findings.WithoutForeignSensitive(context, userId).Where(row =>
            ((plansAll || plannedIds.Contains(row.FacilityId))
                && (row.WorkOrderId == null || known.Any(work => work.Id == row.WorkOrderId)))
            || ((seesAll || seenIds.Contains(row.FacilityId))
                && (mine.Any(id => id == row.ResponsibleId) || row.CreatedBy == userId
                    || duties.Any(
                        work => work.Id == row.CorrectiveWorkOrderId && mine.Any(id => id == work.AssigneeId))
                    || inspected.Any(inspection => inspection.Id == row.InspectionId))));
    }

    internal async Task<Finding> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await Visible(grants, userId).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw FindingRefusals.NotFound();

    internal Task<bool> IsResponsibleAsync(Finding row, Guid userId, CancellationToken cancellationToken) =>
        MembershipsOf(userId).AnyAsync(id => id == row.ResponsibleId, cancellationToken);

    /// <summary>
    /// Whether somebody had no part in the correction: neither responsible, nor the one who handed it over in any round, nor
    /// a worker of the corrective work. Whoever measured the value of the finding is no second person either.
    /// </summary>
    internal async Task<bool> IsIndependentAsync(Finding row, Guid userId, CancellationToken cancellationToken)
    {
        var mine = MembershipsOf(userId);
        return !await IsResponsibleAsync(row, userId, cancellationToken)
            && !await context.HasMeasuredAsync(row.Id, userId, cancellationToken)
            && !await context.FindingCorrections.AnyAsync(
                entry => entry.FindingId == row.Id && entry.CorrectedBy == userId, cancellationToken)
            && !await context.WorkOrders.AnyAsync(
                work => work.Id == row.CorrectiveWorkOrderId
                    && (work.SubmittedBy == userId || mine.Any(id => id == work.AssigneeId)
                        || context.TimeEntries.Any(entry => entry.WorkOrderId == work.Id && entry.UserId == userId)),
                cancellationToken);
    }

    internal async Task<FindingDetails> DescribeAsync(
        Finding row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var item = (await ToItemsAsync([row], grants, userId, cancellationToken)).Single();
        var corrections = await context.FindingCorrections.AsNoTracking().Where(entry => entry.FindingId == row.Id)
            .OrderByDescending(entry => entry.CorrectedAt).ThenByDescending(entry => entry.Id).ToListAsync(cancellationToken);
        var verifications = await context.FindingVerifications.AsNoTracking().Where(entry => entry.FindingId == row.Id)
            .OrderByDescending(entry => entry.DecidedAt).ThenByDescending(entry => entry.Id).ToListAsync(cancellationToken);
        Guid[] userIds =
        [
            row.CreatedBy, .. corrections.Select(entry => entry.CorrectedBy),
            .. verifications.Select(entry => entry.DecidedBy),
        ];
        var names = await context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        var plans = AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId);
        var isOwed = FindingRules.Owed.Contains(row.State);
        var needsOrder = isOwed && row.CorrectiveWorkOrderId is null;
        var isFollowed = needsOrder && await context.HasFollowUpAsync(row, cancellationToken);
        return new FindingDetails(
            row.Id, row.Version, item, row.Description, names.GetValueOrDefault(row.CreatedBy),
            [.. corrections.Select(entry => new FindingCorrectionItem(
                entry.Id, entry.RootCause, entry.Correction, entry.Prevention, names.GetValueOrDefault(entry.CorrectedBy),
                entry.CorrectedAt))],
            [.. verifications.Select(entry => new FindingVerificationItem(
                entry.Id, entry.CorrectionId, entry.Outcome, entry.Reason, names.GetValueOrDefault(entry.DecidedBy),
                entry.DecidedAt))],
            row.InspectionId is { } inspectionId
                && await inspections.Visible(grants, userId).AnyAsync(seen => seen.Id == inspectionId, cancellationToken),
            plans && isOwed, plans && needsOrder && !isFollowed,
            isOwed && (plans || await IsResponsibleAsync(row, userId, cancellationToken)),
            plans && row.State == FindingState.AwaitingVerification
                && await IsIndependentAsync(row, userId, cancellationToken),
            plans && row.State == FindingState.Closed, isFollowed,
            await context.ReadMeasurementAsync(row.Id, cancellationToken), row.SerialNumber, row.NeedsService);
    }

    private static string? NameOf(Dictionary<Guid, string> names, Guid? member) =>
        member is { } known ? names.GetValueOrDefault(known) : null;

    private async Task<Dictionary<Guid, string>> MemberNamesAsync(
        IEnumerable<Guid?> members, CancellationToken cancellationToken) =>
        (await people.ReadAsync([.. members.OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);

    private IQueryable<Finding> Matching(IQueryable<Finding> rows, FindingFilter filter, Guid userId)
    {
        if (filter.Mine)
        {
            var mine = MembershipsOf(userId);
            rows = rows.Where(row => mine.Any(id => id == row.ResponsibleId));
        }

        if (filter.FacilityId is { } facilityId)
        {
            rows = rows.Where(row => row.FacilityId == facilityId);
        }

        if (filter.InspectionId is { } inspectionId)
        {
            rows = rows.Where(row => row.InspectionId == inspectionId);
        }

        if (filter.WorkOrderId is { } workOrderId)
        {
            rows = rows.Where(row => row.WorkOrderId == workOrderId);
        }

        if (filter.ProcedureId is { } procedureId)
        {
            rows = rows.Where(row => context.Inspections.Any(inspection => inspection.Id == row.InspectionId
                && context.PublishedProcedures.Any(
                    version => version.Id == inspection.ProcedureVersionId && version.ProcedureId == procedureId)));
        }

        if (filter.ProgramId is { } programId)
        {
            var asked = context.InspectionsOfProgram(programId);
            rows = rows.Where(row => asked.Any(inspection => inspection.Id == row.InspectionId));
        }

        if (filter.Severity is { } severity)
        {
            rows = rows.Where(row => row.Severity == severity);
        }

        var now = clock.GetUtcNow();
        return filter.State switch
        {
            null => rows,
            FindingListState.Open => rows.Where(row => FindingRules.Owed.Contains(row.State)),
            FindingListState.Overdue => rows.Where(row => FindingRules.Owed.Contains(row.State) && row.DueAt < now),
            FindingListState.AwaitingVerification => rows.Where(row => row.State == FindingState.AwaitingVerification),
            FindingListState.Closed => rows.Where(row => row.State == FindingState.Closed),
            FindingListState.ClosedInTime => rows.Where(
                row => row.State == FindingState.Closed && row.CorrectedAt <= row.DueAt),
            _ => throw new ArgumentOutOfRangeException(nameof(filter), filter.State, "The queue is unknown."),
        };
    }

    internal async Task<IReadOnlyList<FindingItem>> ToItemsAsync(
        IReadOnlyCollection<Finding> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        CancellationToken cancellationToken)
    {
        var workIds = rows.SelectMany(row => new[] { row.WorkOrderId, row.CorrectiveWorkOrderId }).OfType<Guid>().ToList();

        // Sensitive work is named without its details. Work of a hidden type is not named at all.
        var works = await context.WorkOrders.AsNoTracking().WithinTypes(context, userId)
            .Where(work => workIds.Contains(work.Id)).ToDictionaryAsync(work => work.Id, cancellationToken);
        var openable = await workOrders.Visible(grants, userId).Where(work => workIds.Contains(work.Id))
            .Select(work => work.Id).ToListAsync(cancellationToken);
        var teamIds = works.Values.Select(work => work.TeamId).ToList();
        var teams = await context.Teams.Where(team => teamIds.Contains(team.Id))
            .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);
        var facilityIds = rows.Select(row => row.FacilityId).ToList();
        var zones = await context.Facilities.Where(facility => facilityIds.Contains(facility.Id))
            .ToDictionaryAsync(facility => facility.Id, facility => facility.TimeZone, cancellationToken);
        var assetIds = rows.Select(row => row.AssetId).ToList();
        var assets = await context.Assets.Where(asset => assetIds.Contains(asset.Id))
            .Select(asset => new AssetReference(asset.Id, asset.Code, asset.Name, asset.SampleSetId != null))
            .ToDictionaryAsync(asset => asset.Id, cancellationToken);
        var names = await MemberNamesAsync(rows.Select(row => row.ResponsibleId), cancellationToken);
        var paths = await locations.PathAsync(
            [.. rows.Select(row => row.LocationId ?? row.FacilityId).Distinct()], cancellationToken);
        var now = clock.GetUtcNow();
        return
        [
            .. rows.Select(row => new FindingItem(
                row.Id, row.State, row.Severity, row.IsCriticalQuestion, FindingRules.IsOverdue(row, now), row.Title,
                row.FacilityId, [.. paths[row.LocationId ?? row.FacilityId].Select(step => step.Name)],
                row.AssetId is { } assetId ? assets[assetId] : null, row.InspectionId,
                row.WorkOrderId is { } workId ? Describe(works.GetValueOrDefault(workId)) : null,
                row.CorrectiveWorkOrderId is { } orderId ? Describe(works.GetValueOrDefault(orderId)) : null, row.ResponsibleId,
                NameOf(names, row.ResponsibleId), row.DueAt, zones[row.FacilityId], row.CreatedAt, row.CorrectedAt, row.ClosedAt, row.Version)),
        ];

        FindingWork? Describe(WorkOrder? work) => work is null ? null : new(
            work.Number, work.Status, work.TeamId is { } team ? teams[team] : null,
            openable.Contains(work.Id) ? new FindingWorkDetails(work.Id, work.Title) : null);
    }

    private IQueryable<Guid> MembershipsOf(Guid userId) =>
        context.Memberships.Where(member => member.UserId == userId).Select(member => member.Id);
}
