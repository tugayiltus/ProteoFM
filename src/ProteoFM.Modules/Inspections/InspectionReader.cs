using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Reads inspections. What a person sees is decided in <see cref="Visible"/> and nowhere else.</summary>
public sealed class InspectionReader(
    ProteoDbContext context, OrganizationAccess access, WorkMeasures measures, LocationReader locations,
    PersonDirectory people, InspectionForms forms, TimeProvider clock)
{
    public Task<InspectionDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await FindAsync(grants, active.UserId, id, token);
            return await DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The newest first.</summary>
    public Task<Page<InspectionItem>> ListAsync(
        ActiveSession active, InspectionFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = InState(Visible(grants, active.UserId), filter.State).AsNoTracking();
            if (filter.Mine)
            {
                var mine = FilledBy(active.UserId);
                rows = rows.Where(row => mine.Any(own => own.Id == row.Id));
            }

            if (filter.FacilityId is { } facilityId)
            {
                rows = rows.Where(row => row.FacilityId == facilityId);
            }

            if (filter.WorkOrderId is { } workOrderId)
            {
                rows = rows.Where(row => row.WorkOrderId == workOrderId);
            }

            var total = await rows.CountAsync(token);
            var found = await rows.OrderByDescending(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<InspectionItem>(await ToItemsAsync(found, token), total);
        }, cancellationToken);
    }

    /// <summary>The version that the inspection asks. It never changes, so a client can keep it.</summary>
    public Task<PublishedProcedureDetail> ReadProcedureAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await FindAsync(grants, active.UserId, id, token);
            return await context.DescribeAsync(
                await context.PublishedProcedures.SingleAsync(version => version.Id == row.ProcedureVersionId, token), token);
        }, cancellationToken);
    }

    /// <summary>
    /// All inspections of the facilities that a person plans for, and elsewhere those that they fill. The form of work follows
    /// the work itself: it is left out with a type or a sensitive category that is hidden from the person.
    /// </summary>
    internal IQueryable<Inspection> Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var seen = InspectionSight.Of(grants);
        var mine = context.MembershipsOf(userId);
        return Within(userId).Where(row => seen.PlansAll || seen.PlannedIds.Contains(row.FacilityId)
            || ((seen.SeesAll || seen.SeenIds.Contains(row.FacilityId))
                && (mine.Any(id => id == row.AssigneeId) || context.WorkOrders.Any(
                    work => work.Id == row.WorkOrderId && mine.Any(id => id == work.AssigneeId)))));
    }

    /// <summary>Those that name the person, and those of work that is assigned to them now.</summary>
    internal IQueryable<Inspection> FilledBy(Guid userId)
    {
        var mine = context.MembershipsOf(userId);
        return Within(userId).Where(row => mine.Any(id => id == row.AssigneeId) || context.WorkOrders.Any(
            work => work.Id == row.WorkOrderId && mine.Any(id => id == work.AssigneeId)));
    }

    private IQueryable<Inspection> Within(Guid userId)
    {
        var seen = context.WorkOrders.Within(context, userId);
        var controls = context.LastControlsKnownTo(userId);
        return context.Inspections.Where(
            row => (row.WorkOrderId == null || seen.Any(work => work.Id == row.WorkOrderId))
                && (row.LastControlId == null || controls.Any(control => control.Id == row.LastControlId)));
    }

    internal async Task<Inspection> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await Visible(grants, userId).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw InspectionRefusals.NotFound();

    /// <summary>True for the person who fills it, as long as they are a technician of the facility.</summary>
    internal async Task<bool> IsFilledByAsync(
        Inspection row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        AssignmentRules.IsTechnician(grants, row.FacilityId)
        && await FilledBy(userId).AnyAsync(mine => mine.Id == row.Id, cancellationToken);

    /// <summary>Work that rests or was delivered takes no answers, so its present time records cover the filling.</summary>
    internal async Task<bool> TakesAnswersAsync(Inspection row, CancellationToken cancellationToken) =>
        row is { Status: InspectionStatus.Open, StartedAt: not null }
        && (row.WorkOrderId is not { } workId || await context.WorkOrders.AnyAsync(
            work => work.Id == workId && work.Status == WorkOrderStatus.InProgress, cancellationToken));

    internal async Task<InspectionDetails> DescribeAsync(
        Inspection row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var item = (await ToItemsAsync([row], cancellationToken)).Single();
        var form = await forms.ReadAsync(row, cancellationToken);
        var fills = await IsFilledByAsync(row, grants, userId, cancellationToken);
        return new InspectionDetails(
            row.Id, row.Version, item, await DescribeAnswersAsync(form, cancellationToken),
            await DescribeEvidenceAsync(row, form, cancellationToken), form.Evaluation.Fields,
            form.Result, row.AnswersVersion, await NameOfAsync(row.CreatedBy, cancellationToken), row.CreatedAt,
            await NameOfAsync(row.HandedInBy, cancellationToken), row.CancelledAt, row.CancelReason,
            fills && row is { Status: InspectionStatus.Open, StartedAt: null },
            fills && await TakesAnswersAsync(row, cancellationToken),
            row.Status == InspectionStatus.Open
                && AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId),
            await DescribeReviewsAsync(row.Id, userId, cancellationToken));
    }

    internal async Task<IReadOnlyList<InspectionItem>> ToItemsAsync(
        IReadOnlyCollection<Inspection> rows, CancellationToken cancellationToken)
    {
        var workIds = rows.Select(row => row.WorkOrderId).OfType<Guid>().ToList();
        var works = await measures.WithDue(context.WorkOrders.Where(work => workIds.Contains(work.Id)))
            .Select(row => new { row.Work, row.DueAt })
            .ToDictionaryAsync(row => row.Work.Id, cancellationToken);
        var versionIds = rows.Select(row => row.ProcedureVersionId).ToList();
        var versions = await context.PublishedProcedures.Where(version => versionIds.Contains(version.Id))
            .Select(version => new { version.Id, Bound = new BoundProcedure(version.ProcedureId, version.Number, version.Title) })
            .ToDictionaryAsync(version => version.Id, version => version.Bound, cancellationToken);
        var checkpointIds = rows.Select(row => row.RoundCheckpointId).OfType<Guid>().ToList();
        var rounds = await context.InspectionRoundCheckpoints.Where(row => checkpointIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.RoundId, cancellationToken);
        var controlIds = rows.Select(row => row.LastControlId).OfType<Guid>().ToList();
        var controlled = await context.LastControls.Where(row => controlIds.Contains(row.Id))
            .Join(context.WorkOrders, row => row.WorkOrderId, work => work.Id, (row, work) => new { row.Id, Work = work })
            .ToDictionaryAsync(row => row.Id, row => row.Work, cancellationToken);
        var roundIds = rounds.Values.Distinct().ToList();
        var cleaningIds = await context.CleaningRounds.Where(row => roundIds.Contains(row.RoundId))
            .Select(row => row.RoundId).ToListAsync(cancellationToken);
        var patrolIds = await context.PatrolRounds.Where(row => roundIds.Contains(row.RoundId))
            .Select(row => row.RoundId).ToListAsync(cancellationToken);
        var facilityIds = rows.Select(row => row.FacilityId).ToList();
        var zones = await context.Facilities.Where(facility => facilityIds.Contains(facility.Id))
            .ToDictionaryAsync(facility => facility.Id, facility => facility.TimeZone, cancellationToken);

        // The place, the asset, the person and the due time of a form of work are those of the work at this moment. The hand-in
        // ends that for the place and the asset, because they say what was inspected.
        var placed = rows.Select(row =>
        {
            var work = row.WorkOrderId is { } id ? works[id] : null;
            var placing = row.Status == InspectionStatus.HandedIn ? null : work;
            return new
            {
                Row = row,
                work?.Work,
                Place = (placing is null ? row.LocationId : placing.Work.LocationId) ?? row.FacilityId,
                AssetId = placing is null ? row.AssetId : placing.Work.AssetId,
                AssigneeId = work is null ? row.AssigneeId : work.Work.AssigneeId,
                DueAt = work is null ? row.DueAt : work.DueAt,
            };
        }).ToList();
        var assetIds = placed.Select(entry => entry.AssetId).ToList();
        var assets = await context.Assets.Where(asset => assetIds.Contains(asset.Id))
            .Select(asset => new AssetReference(asset.Id, asset.Code, asset.Name, asset.SampleSetId != null))
            .ToDictionaryAsync(asset => asset.Id, cancellationToken);
        var members = (await people.ReadAsync(
            [.. placed.Select(entry => entry.AssigneeId).OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        var paths = await locations.PathAsync([.. placed.Select(entry => entry.Place).Distinct()], cancellationToken);
        var inspectionIds = rows.Select(row => row.Id).ToList();
        var critical = (await context.Findings.AsNoTracking()
            .Where(finding => finding.Severity == FindingSeverity.Critical
                && inspectionIds.Any(id => id == finding.InspectionId))
            .ToListAsync(cancellationToken)).ToLookup(finding => finding.InspectionId!.Value);
        var now = clock.GetUtcNow();
        return
        [
            .. placed.Select(entry => new InspectionItem(
                entry.Row.Id, entry.Row.Status, entry.Row.Status == InspectionStatus.Open && entry.DueAt < now,
                versions[entry.Row.ProcedureVersionId],
                entry.Work is { } work ? new InspectedWork(work.Id, work.Number, work.Title) : null,
                entry.Row.FacilityId, [.. paths[entry.Place].Select(step => step.Name)],
                entry.AssetId is { } assetId ? assets[assetId] : null,
                entry.AssigneeId is { } assigneeId ? members.GetValueOrDefault(assigneeId) : null,
                entry.DueAt, zones[entry.Row.FacilityId], entry.Row.StartedAt, entry.Row.HandedInAt,
                entry.Row.Score, entry.Row.IsNonconforming, IsConforming(entry.Row, critical[entry.Row.Id]),
                entry.Row.Version, entry.Row.RoundCheckpointId is { } checkpointId ? rounds[checkpointId] : null,
                entry.Row.LastControlId is { } controlId && controlled[controlId] is { } finished
                    ? new InspectedWork(finished.Id, finished.Number, finished.Title)
                    : null,
                entry.Row.RoundCheckpointId is { } stopId && cleaningIds.Contains(rounds[stopId]),
                entry.Row.RoundCheckpointId is { } pointId && patrolIds.Contains(rounds[pointId]))),
        ];
    }

    /// <summary>
    /// A critical finding has to be closed, and a critical failure needs such a finding: an inspection from the time before
    /// there were findings stays as it was handed in.
    /// </summary>
    private static bool? IsConforming(Inspection row, IEnumerable<Finding> critical)
    {
        var findings = critical.ToList();
        return row.IsNonconforming is { } failed
            ? findings.TrueForAll(finding => finding.State == FindingState.Closed)
                && (!failed || findings.Exists(finding => finding.IsCriticalQuestion))
            : null;
    }

    internal async Task<InspectionHeading> ReadHeadingAsync(Inspection row, CancellationToken cancellationToken)
    {
        var item = (await ToItemsAsync([row], cancellationToken)).Single();
        return new InspectionHeading(
            await context.Tenants.Select(tenant => tenant.Name).SingleAsync(cancellationToken), item.TimeZone, item.Path,
            item.Asset is { } asset ? $"{asset.Code} {asset.Name}" : null,
            item.Work is { } work ? $"{work.Number} {work.Title}" : null);
    }

    /// <summary>A form of work is late when its work is.</summary>
    private IQueryable<Inspection> InState(IQueryable<Inspection> rows, InspectionState? state)
    {
        var open = rows.Where(row => row.Status == InspectionStatus.Open);
        var now = clock.GetUtcNow();
        var lateWork = measures.WithDue(context.WorkOrders).Where(row => row.DueAt < now).Select(row => row.Work.Id);
        return state switch
        {
            null => rows,
            InspectionState.Open => open,
            InspectionState.Late => open.Where(
                row => row.DueAt < now || (row.WorkOrderId != null && lateWork.Contains(row.WorkOrderId.Value))),
            InspectionState.HandedIn => rows.Where(row => row.Status == InspectionStatus.HandedIn),
            InspectionState.Cancelled => rows.Where(row => row.Status == InspectionStatus.Cancelled),
            _ => throw new ArgumentOutOfRangeException(nameof(state)),
        };
    }

    private async Task<IReadOnlyList<InspectionAnswerItem>> DescribeAnswersAsync(
        InspectionForm form, CancellationToken cancellationToken)
    {
        var names = await NamesOfAsync([.. form.Answers.Select(answer => answer.Row.AnsweredBy)], cancellationToken);
        return
        [
            .. form.Answers.Select(answer => new InspectionAnswerItem(
                answer.Row.FieldId, answer.Row.Version, form.IsVisible(answer.Row.FieldId) ? answer.Content : null,
                names.GetValueOrDefault(answer.Row.AnsweredBy), answer.Row.AnsweredAt)),
        ];
    }

    private async Task<IReadOnlyList<InspectionReviewItem>> DescribeReviewsAsync(
        Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var reviews = await context.InspectionReviews.AsNoTracking().Where(review => review.InspectionId == id)
            .OrderBy(review => review.ReviewedAt).ThenBy(review => review.FieldId).ToListAsync(cancellationToken);
        var names = await NamesOfAsync([.. reviews.Select(review => review.ReviewedBy)], cancellationToken);
        return
        [
            .. reviews.Select(review => new InspectionReviewItem(
                review.FieldId, review.DocumentId, review.VideoId, names.GetValueOrDefault(review.ReviewedBy),
                review.ReviewedAt, review.ReviewedBy == userId)),
        ];
    }

    private async Task<IReadOnlyList<InspectionEvidenceItem>> DescribeEvidenceAsync(
        Inspection row, InspectionForm form, CancellationToken cancellationToken)
    {
        var shown = form.Evidence.Where(piece => form.IsVisible(piece.Row.FieldId)).ToList();
        var names = await NamesOfAsync([.. shown.Select(piece => piece.Row.CreatedBy)], cancellationToken);
        var fileIds = shown.Select(piece => piece.Row.FileId).OfType<Guid>().ToList();
        var files = await context.DescribeFiles(context.Files.Where(file => fileIds.Contains(file.Id)))
            .ToDictionaryAsync(file => file.Id, cancellationToken);

        // The worker can delete a refused file after the evidence was read. It then looks like every piece without its file.
        return
        [
            .. shown.Select(present =>
            {
                var piece = present.Row;
                return new InspectionEvidenceItem(
                    piece.Id, piece.FieldId, piece.Version, form.CategoryOf(present), piece.OriginalId,
                    form.IsShown(present, row),
                    piece.FileId is { } fileId ? files.GetValueOrDefault(fileId) : null, piece.Note,
                    names.GetValueOrDefault(piece.CreatedBy), piece.CreatedAt, piece.RemovedAt,
                    piece.SignedAt is { } signedAt
                        ? new InspectionSignature(
                            piece.SignerRole!, piece.Declaration!, piece.SignedAnswersVersion!.Value, signedAt,
                            form.IsSigned(present, row))
                        : null,
                    piece.Marks);
            }),
        ];
    }

    private Task<Dictionary<Guid, string>> NamesOfAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);

    private Task<string?> NameOfAsync(Guid? userId, CancellationToken cancellationToken) =>
        context.MemberProfiles.Where(profile => profile.UserId == userId)
            .Select(profile => profile.DisplayName).FirstOrDefaultAsync(cancellationToken);
}
