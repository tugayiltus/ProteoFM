using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.WorkPermits;

/// <param name="Search">A part of the title or the description of the work, or its number.</param>
public sealed record WorkPermitFilter(
    string? Search = null, WorkPermitState? State = null, Guid? PermitTypeId = null, Guid? FacilityId = null);

/// <param name="Place">Where the permit counts. The work can have another place since.</param>
/// <param name="TimeZone">The time zone of the facility, in which the period is shown.</param>
/// <param name="ApplicantName">Empty when the person is not a member any more.</param>
public sealed record WorkPermitItem(
    Guid Id, PermitTypeReference Type, WorkPermitState State, Guid WorkOrderId, string WorkOrderNumber,
    string WorkOrderTitle, IReadOnlyList<string> Place, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
    string TimeZone, string? ApplicantName);

/// <param name="Id">The membership.</param>
/// <param name="IsQualified">False when the person misses a skill that the type asks for.</param>
public sealed record PermitCrewPerson(Guid Id, string Name, bool IsActive, bool IsQualified);

/// <summary>One step in the life of a permit.</summary>
/// <param name="ActorName">Empty for the system, and when the person is not a member any more.</param>
public sealed record PermitStepItem(PermitAction Action, string? ActorName, DateTimeOffset At, string? Note);

/// <param name="TypeVersion">The number of the version whose terms the permit has.</param>
/// <param name="Gap">What has changed since the permit was written. Null while it still fits the work and the type.</param>
/// <param name="ApprovalFileId">The picture with the signature of the approver, a file of the work.</param>
/// <param name="HandBackFileId">The picture with the signature at the hand-back.</param>
/// <param name="Actions">What this person may do with it now.</param>
/// <param name="IsOwn">True when this person has a part in the work, so somebody else decides.</param>
public sealed record WorkPermitDetails(
    WorkPermitItem Item, int TypeVersion, PermitTerms Terms, string? ExtraMeasures, IReadOnlyList<PermitCrewPerson> Crew,
    PermitGap? Gap, PermitStop? StopReason, IReadOnlyList<PermitStepItem> Steps, Guid? ApprovalFileId,
    Guid? HandBackFileId, Guid? RenewedFromId, IReadOnlyList<PermitAction> Actions, bool IsOwn, int Version);

/// <param name="Gap">Why the assigned person may not work now. Null when there is a valid permit.</param>
/// <param name="IsOwn">True when the work order itself needs it, false when its kind or its category does.</param>
public sealed record PermitNeedItem(PermitTypeReference Type, PermitGap? Gap, bool IsOwn);

/// <summary>A need of the work order that somebody took away.</summary>
/// <param name="LiftedByName">Empty when the person is not a member any more.</param>
public sealed record PermitLiftItem(PermitTypeReference Type, string? LiftedByName, DateTimeOffset LiftedAt, string Reason);

/// <summary>What a work order needs before anybody starts it, and the permits that it has.</summary>
/// <param name="Lifted">The needs that somebody took away, the latest first.</param>
/// <param name="CanRequest">True when this person may ask for a permit.</param>
/// <param name="CanRequire">True when this person may say that the work needs a permit.</param>
/// <param name="CanLift">True when this person may also take such a need away.</param>
public sealed record WorkOrderPermits(
    IReadOnlyList<PermitNeedItem> Needs, IReadOnlyList<PermitLiftItem> Lifted, IReadOnlyList<WorkPermitItem> Permits,
    bool CanRequest, bool CanRequire, bool CanLift);

/// <summary>Reads permits. A person sees a permit exactly when they see its work.</summary>
public sealed class PermitReader(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, AssignmentRules assignments,
    LocationReader locations, PersonDirectory people, PermitGate gate)
{
    /// <summary>The permits by the end of their period, the latest first.</summary>
    public Task<Page<WorkPermitItem>> ListAsync(
        ActiveSession active, WorkPermitFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var works = WorkOrderReader.Search(reader.Visible(grants, active.UserId), filter.Search);
            var rows = context.WorkPermits.AsNoTracking().Where(row =>
                (filter.State == null || row.State == filter.State)
                && (filter.PermitTypeId == null || row.PermitTypeId == filter.PermitTypeId)
                && works.Any(work => work.Id == row.WorkOrderId
                    && (filter.FacilityId == null || work.FacilityId == filter.FacilityId)));
            var found = await rows.OrderByDescending(row => row.ValidUntil).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<WorkPermitItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkPermitDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var permit = await context.WorkPermits.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw PermitRefusals.NotFound();
            var work = await reader.FindAsync(grants, active.UserId, permit.WorkOrderId, token);
            return await DescribeAsync(permit, work, grants, active, token);
        }, cancellationToken);
    }

    /// <summary>What a work order needs, and its permits with the newest first.</summary>
    public Task<WorkOrderPermits> ReadOfWorkAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
            await DescribeWorkAsync(
                await reader.FindAsync(grants, active.UserId, workOrderId, token), grants, active, token),
            cancellationToken);
    }

    /// <summary>The people who may work on it, and whether they have the skills that the type asks for.</summary>
    public Task<IReadOnlyList<PermitCrewPerson>> ReadCrewAsync(
        ActiveSession active, Guid workOrderId, Guid permitTypeId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync<IReadOnlyList<PermitCrewPerson>>(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            if (!AccessRules.IsAllowed(grants, Permission.RequestWorkPermits, work.FacilityId))
            {
                throw PermitRefusals.Forbidden();
            }

            var newest = await context.NewestPermitTermsAsync(permitTypeId, token)
                ?? throw PermitRefusals.TypeUnpublished();
            var ids = await assignments.TechniciansFor(work).Select(member => member.Id).ToListAsync(token);
            return await ReadPeopleAsync(ids, PermitTermsJson.Read(newest.Terms), active.Language, token);
        }, cancellationToken);
    }

    internal async Task<WorkOrderPermits> DescribeWorkAsync(
        WorkOrder work, IReadOnlyCollection<AccessGrant> grants, ActiveSession active, CancellationToken cancellationToken)
    {
        var needs = await gate.NeedsOfAsync(work, work.AssigneeId, cancellationToken);
        var own = await context.WorkPermitRequirements.AsNoTracking().Where(row => row.WorkOrderId == work.Id)
            .ToListAsync(cancellationToken);
        var lifted = own.Where(row => row.LiftedAt is not null).OrderByDescending(row => row.LiftedAt).ToList();
        var types = await ReadTypesAsync(
            [.. needs.Select(need => need.TypeId).Union(lifted.Select(row => row.PermitTypeId))], cancellationToken);
        var names = await NamesAsync([.. lifted.Select(row => row.LiftedBy!.Value).Distinct()], cancellationToken);
        var permits = await context.WorkPermits.AsNoTracking().Where(row => row.WorkOrderId == work.Id)
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).ToListAsync(cancellationToken);
        var takes = work.SampleSetId is null && PermitRules.TakesPermits(work.Status);
        var approves = AccessRules.IsAllowed(grants, Permission.ApproveWorkPermits, work.FacilityId);
        return new(
            [.. needs.Select(need => new PermitNeedItem(types[need.TypeId], need.Gap,
                own.Exists(row => row.LiftedAt is null && row.PermitTypeId == need.TypeId)))],
            [.. lifted.Select(row => new PermitLiftItem(
                types[row.PermitTypeId], names.GetValueOrDefault(row.LiftedBy!.Value), row.LiftedAt!.Value,
                row.LiftReason!))],
            await ToItemsAsync(permits, cancellationToken),
            takes && AccessRules.IsAllowed(grants, Permission.RequestWorkPermits, work.FacilityId),
            takes && (approves || AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId)),
            takes && approves && !await context.HasPartAsync(work, active.UserId, cancellationToken));
    }

    internal async Task<WorkPermitDetails> DescribeAsync(
        WorkPermit permit, WorkOrder work, IReadOnlyCollection<AccessGrant> grants, ActiveSession active,
        CancellationToken cancellationToken)
    {
        var version = await context.WorkPermitTypeVersions.AsNoTracking()
            .SingleAsync(row => row.Id == permit.TypeVersionId, cancellationToken);
        var terms = PermitTermsJson.Read(version.Terms);
        var crew = await context.WorkPermitCrew.Where(row => row.PermitId == permit.Id).Select(row => row.MembershipId)
            .ToListAsync(cancellationToken);
        var isOpen = permit.State is WorkPermitState.Draft or WorkPermitState.Submitted or WorkPermitState.Reviewed
            or WorkPermitState.Approved or WorkPermitState.Active;
        var hasPart = await context.HasPartAsync(work, active.UserId, cancellationToken);
        return new(
            (await ToItemsAsync([permit], cancellationToken))[0], version.Number, terms, permit.ExtraMeasures,
            await ReadPeopleAsync(crew, terms, active.Language, cancellationToken),
            isOpen ? await gate.ContentGapOfAsync(permit, work, cancellationToken) : null, permit.StopReason,
            await ReadStepsAsync(permit, cancellationToken), permit.ApprovalFileId, permit.HandBackFileId,
            permit.RenewedFromId,
            [.. Enum.GetValues<PermitAction>().Where(action => MayTake(action, permit, work, grants, active.UserId, hasPart))],
            hasPart, permit.Version);
    }

    /// <summary>Whether a person has the right for a step and may take it as this person. The state is asked as well.</summary>
    private static bool MayTake(
        PermitAction action, WorkPermit permit, WorkOrder work, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        bool hasPart) =>
        PermitRules.Allows(permit.State, permit.StartedAt is not null, action) && HasRight(action, grants, work.FacilityId)
        && (action is PermitAction.HandBack or PermitAction.Close or PermitAction.Withdraw or PermitAction.Refuse
            or PermitAction.Suspend || PermitRules.TakesPermits(work.Status))
        && (!IsForApplicant(action) || permit.ApplicantId == userId)
        && (!IsDecision(action) || PermitRules.MayDecide(action, permit, userId, hasPart));

    internal static bool HasRight(PermitAction action, IReadOnlyCollection<AccessGrant> grants, Guid facilityId) =>
        action switch
        {
            PermitAction.Edit or PermitAction.Submit or PermitAction.Withdraw or PermitAction.Renew =>
                AccessRules.IsAllowed(grants, Permission.RequestWorkPermits, facilityId),
            PermitAction.Review or PermitAction.Approve or PermitAction.Refuse or PermitAction.Close =>
                AccessRules.IsAllowed(grants, Permission.ApproveWorkPermits, facilityId),
            PermitAction.Start or PermitAction.HandBack =>
                AccessRules.IsAllowed(grants, Permission.StartWorkPermits, facilityId),
            PermitAction.Suspend => AccessRules.IsAllowed(grants, Permission.StartWorkPermits, facilityId)
                || AccessRules.IsAllowed(grants, Permission.ApproveWorkPermits, facilityId),
            _ => false,
        };

    internal static bool IsForApplicant(PermitAction action) =>
        action is PermitAction.Edit or PermitAction.Submit or PermitAction.Withdraw;

    internal static bool IsDecision(PermitAction action) =>
        action is PermitAction.Review or PermitAction.Approve or PermitAction.Refuse or PermitAction.Close;

    private async Task<IReadOnlyList<PermitCrewPerson>> ReadPeopleAsync(
        List<Guid> ids, PermitTerms terms, string language, CancellationToken cancellationToken)
    {
        var unqualified = await context.UnqualifiedAsync(ids, terms.SkillIds, cancellationToken);
        return [.. (await people.ReadSortedAsync(ids, language, cancellationToken)).Select(person =>
            new PermitCrewPerson(person.Id, person.Name, person.IsActive, !unqualified.Contains(person.Id)))];
    }

    private async Task<List<PermitStepItem>> ReadStepsAsync(WorkPermit permit, CancellationToken cancellationToken)
    {
        (PermitAction Action, Guid? UserId, DateTimeOffset? At, string? Note)[] steps =
        [
            (PermitAction.Submit, permit.ApplicantId, permit.SubmittedAt, null),
            (PermitAction.Review, permit.ReviewedBy, permit.ReviewedAt, null),
            (permit.State is WorkPermitState.Refused ? PermitAction.Refuse : PermitAction.Approve, permit.DecidedBy,
                permit.DecidedAt, permit.DecisionNote),
            (PermitAction.Start, permit.StartedBy, permit.StartedAt, null),
            (PermitAction.Suspend, permit.StoppedBy, permit.StoppedAt, permit.StopNote),
            (PermitAction.HandBack, permit.HandedBackBy, permit.HandedBackAt, permit.HandBackNote),
            (PermitAction.Close, permit.ClosedBy, permit.ClosedAt, null),
        ];
        var names = await NamesAsync([.. steps.Select(step => step.UserId).OfType<Guid>().Distinct()], cancellationToken);
        return [.. steps.Where(step => step.At is not null).OrderBy(step => step.At).Select(step => new PermitStepItem(
            step.Action, step.UserId is { } user ? names.GetValueOrDefault(user) : null, step.At!.Value, step.Note))];
    }

    private Task<Dictionary<Guid, string>> NamesAsync(List<Guid> userIds, CancellationToken cancellationToken) =>
        context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);

    private Task<Dictionary<Guid, PermitTypeReference>> ReadTypesAsync(
        List<Guid> ids, CancellationToken cancellationToken) =>
        context.WorkPermitTypes.Where(row => ids.Contains(row.Id))
            .Select(row => new PermitTypeReference(row.Id, row.Key, row.Name))
            .ToDictionaryAsync(row => row.Id, cancellationToken);

    private async Task<List<WorkPermitItem>> ToItemsAsync(List<WorkPermit> rows, CancellationToken cancellationToken)
    {
        var workIds = rows.Select(row => row.WorkOrderId).Distinct().ToList();
        var works = await context.WorkOrders.AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var facilityIds = works.Values.Select(work => work.FacilityId).Distinct().ToList();
        var zones = await context.Facilities.Where(row => facilityIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.TimeZone, cancellationToken);
        Guid PlaceOf(WorkPermit row) => row.ScopeLocationId ?? works[row.WorkOrderId].FacilityId;
        var paths = await locations.PathAsync([.. rows.Select(PlaceOf).Distinct()], cancellationToken);
        var types = await ReadTypesAsync([.. rows.Select(row => row.PermitTypeId).Distinct()], cancellationToken);
        var names = await NamesAsync([.. rows.Select(row => row.ApplicantId).Distinct()], cancellationToken);
        return [.. rows.Select(row => new WorkPermitItem(
            row.Id, types[row.PermitTypeId], row.State, row.WorkOrderId, works[row.WorkOrderId].Number,
            works[row.WorkOrderId].Title, [.. paths[PlaceOf(row)].Select(step => step.Name)], row.ValidFrom,
            row.ValidUntil, zones[works[row.WorkOrderId].FacilityId], names.GetValueOrDefault(row.ApplicantId)))];
    }
}
