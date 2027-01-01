using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>The relation of the person who asks to the work.</summary>
public enum WorkOrderGroup
{
    AssignedToMe,
    MyTeams,
    MyDepartments,
    MyRequests,
    CreatedByMe,

    /// <summary>All of the others together. Work that belongs to several of them is there once.</summary>
    AllMine,
}

/// <param name="Search">A part of the title or the description, or the number.</param>
/// <param name="DueFrom">Only work that is due at this time or later.</param>
/// <param name="DueTo">Only work that is due before this time.</param>
/// <param name="Unassigned">True for work without a person, false for work with one.</param>
/// <param name="IsRequest">True for work that came from the portal, false for work that was entered directly.</param>
/// <param name="Measure">Only the work that a figure of the dashboard or of a report counts.</param>
/// <param name="Period">Only work that was there on one of these days. Narrows completed and cancelled work further.</param>
/// <param name="Source">Only work that came from there. A source that does not exist yet is refused.</param>
/// <param name="Stage">Only work that has come this far, without samples.</param>
public sealed record WorkOrderFilter(
    string? Search = null, WorkOrderStatus? Status = null, WorkPriority? Priority = null, Guid? FacilityId = null,
    Guid? AssetId = null, Guid? TeamId = null, Guid? DepartmentId = null, Guid? AssigneeId = null,
    Guid? WorkTypeId = null, Guid? CategoryId = null, DateTimeOffset? DueFrom = null, DateTimeOffset? DueTo = null,
    bool? Unassigned = null, bool? IsRequest = null, WorkOrderGroup? Group = null,
    WorkMeasure? Measure = null, WorkPeriod? Period = null, WorkSource? Source = null, WorkStage? Stage = null,
    WorkColumn? Column = null);

/// <param name="TimeZone">The time zone of the facility, in which the due date is shown.</param>
/// <param name="DueAt">The date that a planner has set, otherwise the target of the policy.</param>
/// <param name="QueueName">The team or the department that holds the work.</param>
/// <param name="CreatedByName">Who entered the work or asked for it. Empty when the person is not a member any more.</param>
/// <param name="Source">Empty when a person entered it.</param>
/// <param name="RemainingMinutes">
/// The time until it is due, below zero when it is late. Empty without a due date and for work that has ended.
/// </param>
/// <param name="IsSample">True for a record that came with the samples of a trial.</param>
public sealed record WorkOrderItem(
    Guid Id, string Number, bool IsRequest, WorkOrderStatus Status, WorkPriority Priority, string Title,
    IReadOnlyList<string> Place, AssetReference? Asset, string? AssigneeName, string? QueueName, DateTimeOffset? DueAt,
    string TimeZone, DateTimeOffset CreatedAt, Guid FacilityId, WorkTypeReference WorkType, string? CreatedByName,
    int? EstimateMinutes, WorkSource? Source, int? RemainingMinutes, int Version, bool IsSample);

/// <summary>A choice with the name that people know.</summary>
public sealed record NamedReference(Guid Id, string Name);

/// <summary>The kind of work. A kind of the system has a key and no name.</summary>
public sealed record WorkTypeReference(Guid Id, string? Key, string? Name);

/// <param name="TimeZone">The time zone of the facility, in which the due date is shown and entered.</param>
/// <param name="CreatedByName">Who entered the work or asked for it.</param>
/// <param name="RequesterMessage">What the person who asked can read.</param>
/// <param name="InternalNote">What only the organization reads.</param>
/// <param name="Solution">What was done, in the words of the person who delivered the work.</param>
/// <param name="ClosureCode">How the work ended.</param>
/// <param name="SubmittedAt">When the work was delivered last.</param>
/// <param name="ReviewNote">Why the work was returned or reopened.</param>
/// <param name="PostponedUntil">When postponed work comes back.</param>
/// <param name="ClosedAt">Set while the work is closed.</param>
/// <param name="Evidence">What the category asks for before the work is delivered.</param>
/// <param name="Files">The photos of the request. The files of the work have a list of their own.</param>
/// <param name="Form">What the person entered in the form of the service. Empty without one.</param>
/// <param name="Sla">Empty for work that began without a policy.</param>
/// <param name="Template">The template that filled the work.</param>
/// <param name="Procedure">The version whose questions the work asks. Empty for simple work.</param>
/// <param name="CanBindProcedure">
/// True when this person may choose another procedure or template. After the first start nobody may.
/// </param>
/// <param name="CanEdit">True when this person may change it in its present state.</param>
/// <param name="CanCancel">True when this person may cancel it in its present state.</param>
/// <param name="CanAssign">True when this person may give it to somebody else in its present state.</param>
/// <param name="Escalations">The oldest first.</param>
/// <param name="Steps">
/// Who had to agree before the last approval, for the people who may manage the work. Empty for everybody else and without a rule.
/// </param>
/// <param name="CanEscalate">True when this person may say that the work needs attention.</param>
/// <param name="CanPostpone">True when this person may put it aside until a later time.</param>
/// <param name="CanClaim">True when this person may take it out of the queue.</param>
/// <param name="CanWork">True when this person is assigned and may work on it. The state decides what is next.</param>
/// <param name="CanReview">True when this person may close, return or reopen it. The state decides which.</param>
/// <param name="Version">Has to come back with a change.</param>
/// <param name="IsSample">True for a record that came with the samples of a trial.</param>
/// <param name="IsGuest">True for a request of somebody without an account. The name of the person is empty then.</param>
public sealed record WorkOrderDetails(
    Guid Id, string Number, bool IsRequest, WorkOrderStatus Status, Guid FacilityId, string TimeZone, Guid? LocationId,
    IReadOnlyList<string> Place, AssetReference? Asset, NamedReference? Category, WorkTypeReference WorkType,
    WorkPriority Priority, string Title, string Description, DateTimeOffset? DueAt, int? EstimateMinutes, DateTimeOffset? RemindAt,
    PersonItem? Assignee, NamedReference? Team, NamedReference? Department, string? CreatedByName,
    DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? RequesterMessage, string? InternalNote,
    string? CancelReason, HoldReason? HoldReason, string? HoldNote, string? Solution, NamedReference? ClosureCode,
    DateTimeOffset? SubmittedAt, string? ReviewNote, DateTimeOffset? PostponedUntil, DateTimeOffset? ClosedAt,
    EvidenceRule Evidence, IReadOnlyList<PortalFile> Files, RequestForm? Form, SlaSummary? Sla,
    IReadOnlyList<EscalationItem> Escalations, IReadOnlyList<ApprovalStepItem> Steps, NamedReference? Template, BoundProcedure? Procedure, bool CanBindProcedure,
    bool CanEdit, bool CanCancel, bool CanAssign, bool CanEscalate,
    bool CanPostpone, bool CanClaim, bool CanWork, bool CanReview, int Version, bool IsSample, bool IsGuest);

/// <param name="Level">1 to 3 when its time ran out, empty when a person escalated.</param>
/// <param name="ActorName">Empty for a level, and when the person is not a member any more.</param>
public sealed record EscalationItem(Guid Id, int? Level, string? Reason, string? ActorName, DateTimeOffset CreatedAt);

/// <summary>What was promised for the work since its beginning or its last reopening.</summary>
/// <param name="ResponseDueAt">Empty without such a target and after a reopening.</param>
/// <param name="ResolutionDueAt">Empty when the policy has no target for the priority.</param>
/// <param name="PausedAt">Set while the clock stands still. The targets move when it goes on.</param>
/// <param name="EndedAt">Set when the work is closed, cancelled or rejected.</param>
/// <param name="IsResponseLate">True when the response came after its target, or is still missing after it.</param>
/// <param name="IsResolutionLate">True when the end came after its target, or is still missing after it.</param>
public sealed record SlaSummary(
    DateTimeOffset StartedAt, DateTimeOffset? ResponseDueAt, DateTimeOffset? RespondedAt,
    DateTimeOffset? ResolutionDueAt, DateTimeOffset? PausedAt, DateTimeOffset? EndedAt, bool IsResponseLate,
    bool IsResolutionLate);

/// <summary>One event in the life of a work order. The name is null when the person is not a member any more.</summary>
/// <param name="FromName">Who had the work before an assignment.</param>
/// <param name="ToName">Who got it with the assignment.</param>
public sealed record WorkOrderHistoryItem(
    Guid Id, string Action, string? ActorName, DateTimeOffset OccurredAt, string? FromName, string? ToName);

/// <summary>Reads work orders. What a person sees is decided in <see cref="Visible"/> and nowhere else.</summary>
public sealed class WorkOrderReader(
    ProteoDbContext context, OrganizationAccess access, LocationReader locations, PersonDirectory people,
    AssignmentRules rules, WorkMeasures measures, RequestForms forms, ProcedureVersions versions,
    ApprovalStepReader stepReader, TimeProvider clock)
{
    public Task<Page<WorkOrderItem>> ListAsync(
        ActiveSession active, WorkOrderFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = await QueryAsync(grants, active.UserId, filter, token);
            var found = await rows.OrderByDescending(row => row.Year).ThenByDescending(row => row.Sequence)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<WorkOrderItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// The work at a location and at everything below it, never that of a neighbor. A person who may see the location
    /// still sees there only the work that <see cref="Visible"/> gives. The items carry no description.
    /// </summary>
    /// <param name="active">The signed-in person.</param>
    /// <param name="locationId">The location. For a facility it is all work there.</param>
    /// <param name="isOpen">True for what is still to do, with the requests that wait. False for what has ended.</param>
    /// <param name="page">The part of the list.</param>
    /// <param name="cancellationToken">Ends the work early.</param>
    public Task<Page<WorkOrderItem>> ListAtAsync(
        ActiveSession active, Guid locationId, bool isOpen, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewLocations)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var node = await locations.FindAsync(scope, locationId, token);
            var rows = Visible(grants, active.UserId).AsNoTracking().Where(row => row.FacilityId == node.FacilityId);
            if (node.Kind != LocationKind.Facility)
            {
                var below = await locations.Below(node, token);
                rows = rows.Where(row => row.LocationId == node.Id || below.Any(place => place.Id == row.LocationId));
            }

            rows = rows.Where(row => isOpen
                != (row.Status == WorkOrderStatus.Closed || row.Status == WorkOrderStatus.Cancelled
                    || row.Status == WorkOrderStatus.Rejected));
            var found = await rows.OrderByDescending(row => row.Year).ThenByDescending(row => row.Sequence)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<WorkOrderItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
                await DescribeAsync(
                    await FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);
    }

    /// <summary>What happened to a work order, the latest first.</summary>
    public Task<Page<WorkOrderHistoryItem>> ReadHistoryAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await FindAsync(grants, active.UserId, id, token);
            var rows = context.AuditEvents.AsNoTracking()
                .Where(row => row.SubjectType == WorkOrder.Subject && row.SubjectId == work.Id);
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
            var ids = moves.Values.SelectMany(move => new[] { move.FromId, move.ToId }).OfType<Guid>().Distinct();
            var names = (await people.ReadAsync([.. ids], token)).ToDictionary(person => person.Id, person => person.Name);
            string? NameOf(Guid? person) => person is { } known ? names.GetValueOrDefault(known) : null;
            return new Page<WorkOrderHistoryItem>(
                [.. found.Select(row => new WorkOrderHistoryItem(
                    row.Id, row.Action, row.ActorName, row.OccurredAt, NameOf(moves[row.Id].FromId),
                    NameOf(moves[row.Id].ToId)))],
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// The work that a person sees and a filter leaves. The list, the figures, the reports and the exports all read
    /// this, so that they show the same records.
    /// </summary>
    internal async Task<IQueryable<WorkOrder>> QueryAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, WorkOrderFilter filter, CancellationToken cancellationToken)
    {
        if (filter.Source is { } source && !WorkLabels.Offered.Contains(source))
        {
            throw FieldChecks.NotSupported("source");
        }

        var rows = Visible(grants, userId).AsNoTracking();
        if (filter.Measure != WorkMeasure.WaitingForApproval)
        {
            // A request that waits is not work yet. It stands in the approvals.
            rows = rows.Where(row => row.Status != WorkOrderStatus.PendingApproval);
        }

        if (filter.Stage is { } stage)
        {
            var states = WorkLabels.StatesOf(stage);
            rows = WorkMeasures.Worked(rows).Where(row => states.Contains(row.Status));
        }

        rows = OfSource(DueIn(Matching(rows, filter), filter), filter.Source);
        rows = Search(OfGroup(rows, filter.Group, userId), filter.Search);
        if (filter.Column is WorkColumn.Rejected)
        {
            return await measures.RejectedAsync(rows, filter.Period, cancellationToken);
        }

        if (filter.Column is { } column)
        {
            var states = WorkLabels.StatesOf(column);
            rows = WorkMeasures.Worked(rows).Where(row => states.Contains(row.Status));
        }

        return await measures.ApplyAsync(rows, filter.Measure, filter.Period, cancellationToken);
    }

    /// <summary>
    /// The work a person sees: all of the facilities they plan for, and elsewhere what is assigned to them and what
    /// waits without a person in one of their queues. A limit by work type narrows both (ADR-0054), and work of a sensitive
    /// category is left out for all but its teams.
    /// </summary>
    internal IQueryable<WorkOrder> Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var seen = AccessRules.ScopeOf(grants, Permission.ViewWorkOrders)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        var planned = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders);
        var plansAll = planned is { IsWholeOrganization: true };
        var plannedIds = planned?.FacilityIds ?? [];
        var seesAll = seen.IsWholeOrganization;
        var seenIds = seen.FacilityIds ?? [];
        var mine = MembershipsOf(userId);
        return context.WorkOrders.Within(context, userId).Where(row => plansAll || plannedIds.Contains(row.FacilityId)
            || ((seesAll || seenIds.Contains(row.FacilityId))
                && (mine.Any(id => id == row.AssigneeId)
                    || (row.Status == WorkOrderStatus.Open
                        && (context.TeamMembers.Any(member =>
                                member.TeamId == row.TeamId && mine.Contains(member.MembershipId))
                            || context.DepartmentMembers.Any(member =>
                                member.DepartmentId == row.DepartmentId && mine.Contains(member.MembershipId)))))));
    }

    /// <summary>As <see cref="Visible"/>, but whoever has no right to see work anywhere sees none instead of a refusal.</summary>
    internal IQueryable<WorkOrder> VisibleOrNone(IReadOnlyCollection<AccessGrant> grants, Guid userId) =>
        AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is null
            ? context.WorkOrders.Where(row => false)
            : Visible(grants, userId);

    /// <summary>The work that a member's teams and departments hold, whatever its state and whoever does it.</summary>
    internal IQueryable<WorkOrder> InQueuesOf(Guid userId, Guid membershipId) => context.WorkOrders
        .Within(context, userId).Where(row => context.TeamMembers.Any(member =>
            member.TeamId == row.TeamId && member.MembershipId == membershipId)
        || context.DepartmentMembers.Any(member =>
            member.DepartmentId == row.DepartmentId && member.MembershipId == membershipId));

    internal async Task<WorkOrder> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await Visible(grants, userId).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    internal async Task<WorkOrderDetails> DescribeAsync(
        WorkOrder row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var place = row.LocationId ?? row.FacilityId;
        var paths = await locations.PathAsync([place], cancellationToken);
        var zone = await context.Facilities.Where(facility => facility.Id == row.FacilityId)
            .Select(facility => facility.TimeZone).SingleAsync(cancellationToken);
        var asset = await context.Assets.Where(asset => asset.Id == row.AssetId)
            .Select(asset => new AssetReference(asset.Id, asset.Code, asset.Name, asset.SampleSetId != null))
            .SingleOrDefaultAsync(cancellationToken);
        var category = await context.RequestCategories.Where(category => category.Id == row.CategoryId)
            .Select(category => new NamedReference(category.Id, category.Name)).SingleOrDefaultAsync(cancellationToken);
        var type = await context.WorkTypes.Where(type => type.Id == row.WorkTypeId)
            .Select(type => new WorkTypeReference(type.Id, type.Key, type.Name)).SingleAsync(cancellationToken);
        var team = await context.Teams.Where(team => team.Id == row.TeamId)
            .Select(team => new NamedReference(team.Id, team.Name)).SingleOrDefaultAsync(cancellationToken);
        var department = await context.Departments.Where(department => department.Id == row.DepartmentId)
            .Select(department => new NamedReference(department.Id, department.Name))
            .SingleOrDefaultAsync(cancellationToken);
        var assignee = row.AssigneeId is { } assigneeId
            ? (await people.ReadAsync([assigneeId], cancellationToken)).SingleOrDefault()
            : null;
        if (assignee is not null)
        {
            // Somebody who is no longer a technician here cannot open the work any more. The planner has to see that.
            var canWork = await rules.TechniciansFor(row).AnyAsync(
                member => member.Id == assignee.Id, cancellationToken);
            assignee = assignee with { IsActive = canWork };
        }

        var closureCode = await context.ClosureCodes.Where(code => code.Id == row.ClosureCodeId)
            .Select(code => new NamedReference(code.Id, code.Name)).SingleOrDefaultAsync(cancellationToken);
        var evidence = await context.RequestCategories.Where(category => category.Id == row.CategoryId)
            .Select(category => new EvidenceRule(
                category.RequiresPhoto, category.RequiresClosureCode, category.LeastMinutes))
            .SingleOrDefaultAsync(cancellationToken) ?? new EvidenceRule(false, false, null);
        var creator = await context.MemberProfiles.Where(profile => profile.UserId == row.CreatedBy)
            .Select(profile => profile.DisplayName).FirstOrDefaultAsync(cancellationToken);
        var files = await context.Files
            .Where(file => file.WorkOrderId == row.Id && file.Purpose == FilePurpose.Request)
            .OrderBy(file => file.CreatedAt).ThenBy(file => file.Id)
            .Select(file => new PortalFile(file.Id, file.Name, file.Size, file.ScanState)).ToListAsync(cancellationToken);
        var escalations = await context.Escalations.Where(item => item.WorkOrderId == row.Id)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Level)
            .Select(item => new EscalationItem(
                item.Id, item.Level, item.Reason,
                context.MemberProfiles.Where(profile => profile.UserId == item.ActorUserId)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
                item.CreatedAt))
            .ToListAsync(cancellationToken);
        var template = await context.WorkOrderTemplates.Where(template => template.Id == row.TemplateId)
            .Select(template => new NamedReference(template.Id, template.Name)).SingleOrDefaultAsync(cancellationToken);
        var plans = AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId);
        IReadOnlyList<ApprovalStepItem> steps = plans && row.IsRequest
            ? [.. (await stepReader.ReadAsync([row], userId, cancellationToken))[row.Id]]
            : [];
        var claims = WorkOrderRules.Allows(row.Status, WorkOrderAction.Claim)
            && AssignmentRules.IsTechnician(grants, row.FacilityId)
            && await InQueuesOf(userId, await MembershipsOf(userId).SingleAsync(cancellationToken))
                .AnyAsync(work => work.Id == row.Id, cancellationToken);
        var reviews = plans
            && (WorkOrderRules.Allows(row.Status, WorkOrderAction.Close)
                || WorkOrderRules.Allows(row.Status, WorkOrderAction.Reopen))
            && await MayReviewAsync(row, userId, cancellationToken);
        return new WorkOrderDetails(
            row.Id, row.Number, row.IsRequest, row.Status, row.FacilityId, zone, row.LocationId,
            [.. paths[place].Select(step => step.Name)], asset, category, type, row.Priority, row.Title, row.Description,
            row.DueAt, row.EstimateMinutes, row.RemindAt, assignee, team, department, creator, row.CreatedAt, row.DecidedAt,
            row.RequesterMessage, row.InternalNote, row.CancelReason, row.HoldReason, row.HoldNote,
            row.Solution, closureCode, row.SubmittedAt, row.ReviewNote, row.PostponedUntil, row.ClosedAt, evidence, files,
            await forms.ReadAsync(row.Id, files, cancellationToken),
            await ReadSlaAsync(row.Id, cancellationToken), escalations, steps, template,
            await versions.DescribeAsync(row.ProcedureVersionId, cancellationToken),
            plans && WorkOrderRules.MayBindProcedure(row),
            plans && WorkOrderRules.Allows(row.Status, WorkOrderAction.Edit),
            MayPlan(row, grants, WorkOrderAction.Cancel), MayPlan(row, grants, WorkOrderAction.Assign),
            plans && WorkOrderRules.Allows(row.Status, WorkOrderAction.Escalate),
            MayPlan(row, grants, WorkOrderAction.Postpone), claims,
            await IsWorkerAsync(row, grants, userId, cancellationToken), reviews, row.Version,
            row.SampleSetId != null,
            row.IsRequest && await context.GuestRequests.AnyAsync(guest => guest.WorkOrderId == row.Id, cancellationToken));
    }

    private async Task<SlaSummary?> ReadSlaAsync(Guid workOrderId, CancellationToken cancellationToken)
    {
        var period = await context.SlaPeriods.AsNoTracking().Where(row => row.WorkOrderId == workOrderId)
            .OrderByDescending(row => row.StartedAt).ThenByDescending(row => row.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (period is null)
        {
            return null;
        }

        var until = period.EndedAt ?? period.PausedAt ?? clock.GetUtcNow();
        return new SlaSummary(
            period.StartedAt, period.ResponseDueAt, period.RespondedAt, period.ResolutionDueAt, period.PausedAt,
            period.EndedAt, SlaPeriod.IsLate(period.ResponseDueAt, period.RespondedAt ?? until),
            SlaPeriod.IsLate(period.ResolutionDueAt, until));
    }

    /// <summary>True when this person plans the work of the facility and the state of the work allows the action.</summary>
    internal static bool MayPlan(WorkOrder row, IReadOnlyCollection<AccessGrant> grants, WorkOrderAction action) =>
        AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId)
        && WorkOrderRules.Allows(row.Status, action);

    /// <summary>True for the assigned person, as long as they are a technician of the facility.</summary>
    internal async Task<bool> IsWorkerAsync(
        WorkOrder row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        row.AssigneeId is { } assignee && AssignmentRules.IsTechnician(grants, row.FacilityId)
        && await MembershipsOf(userId).AnyAsync(id => id == assignee, cancellationToken);

    /// <summary>False for everybody who had a part in the work, whatever roles they have.</summary>
    internal async Task<bool> MayReviewAsync(WorkOrder row, Guid userId, CancellationToken cancellationToken)
    {
        var assignee = await context.Memberships.Where(member => member.Id == row.AssigneeId)
            .Select(member => (Guid?)member.UserId).SingleOrDefaultAsync(cancellationToken);
        var workers = await context.TimeEntries.Where(entry => entry.WorkOrderId == row.Id)
            .Select(entry => entry.UserId).Distinct().ToListAsync(cancellationToken);
        if (row.SubmittedBy is { } submitter)
        {
            workers.Add(submitter);
        }

        return WorkOrderRules.MayReview(userId, assignee, workers.ToHashSet());
    }

    /// <summary>Finds a text in the title and the description. A number such as 2026-00012 finds its record.</summary>
    internal static IQueryable<WorkOrder> Search(IQueryable<WorkOrder> rows, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return rows;
        }

        var search = text.Trim();
        var pattern = SearchPattern.Containing(search);
        var (year, sequence) = ReadNumber(search);
        return rows.Where(row => EF.Functions.ILike(row.Title.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || EF.Functions.ILike(row.Description.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
            || (row.Year == year && row.Sequence == sequence));
    }

    /// <summary>Reads a number such as 2026-00012. Anything else matches no record.</summary>
    internal static (int Year, int Sequence) ReadNumber(string text)
    {
        var parts = text.Split('-');
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var sequence)
            ? (year, sequence)
            : (0, 0);
    }

    private static IQueryable<WorkOrder> Matching(IQueryable<WorkOrder> rows, WorkOrderFilter filter) =>
        rows.Where(row => (filter.Status == null || row.Status == filter.Status)
            && (filter.Priority == null || row.Priority == filter.Priority)
            && (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
            && (filter.AssetId == null || row.AssetId == filter.AssetId)
            && (filter.TeamId == null || row.TeamId == filter.TeamId)
            && (filter.DepartmentId == null || row.DepartmentId == filter.DepartmentId)
            && (filter.AssigneeId == null || row.AssigneeId == filter.AssigneeId)
            && (filter.WorkTypeId == null || row.WorkTypeId == filter.WorkTypeId)
            && (filter.CategoryId == null || row.CategoryId == filter.CategoryId)
            && (filter.Unassigned == null || row.AssigneeId == null == filter.Unassigned)
            && (filter.IsRequest == null || row.IsRequest == filter.IsRequest));

    private IQueryable<WorkOrder> DueIn(IQueryable<WorkOrder> rows, WorkOrderFilter filter) =>
        filter.DueFrom is null && filter.DueTo is null
            ? rows
            : measures.WithDue(rows).Where(row => (filter.DueFrom == null || row.DueAt >= filter.DueFrom)
                && (filter.DueTo == null || row.DueAt < filter.DueTo)).Select(row => row.Work);

    /// <summary>A template goes before a finding, so that each piece of work has one source.</summary>
    private IQueryable<WorkOrder> OfSource(IQueryable<WorkOrder> rows, WorkSource? source) => source switch
    {
        WorkSource.Template => rows.Where(row => row.TemplateId != null),
        WorkSource.Event => rows.Where(row => row.TemplateId == null
            && context.Findings.Any(finding => finding.CorrectiveWorkOrderId == row.Id)),
        _ => rows,
    };

    private IQueryable<WorkOrder> OfGroup(IQueryable<WorkOrder> rows, WorkOrderGroup? group, Guid userId)
    {
        var mine = MembershipsOf(userId);
        return group switch
        {
            null => rows,
            WorkOrderGroup.AssignedToMe => rows.Where(row => mine.Any(id => id == row.AssigneeId)),
            WorkOrderGroup.MyTeams => rows.Where(row => context.TeamMembers.Any(member =>
                member.TeamId == row.TeamId && mine.Contains(member.MembershipId))),
            WorkOrderGroup.MyDepartments => rows.Where(row => context.DepartmentMembers.Any(member =>
                member.DepartmentId == row.DepartmentId && mine.Contains(member.MembershipId))),
            WorkOrderGroup.MyRequests => rows.Where(row => row.IsRequest && row.CreatedBy == userId),
            WorkOrderGroup.CreatedByMe => rows.Where(row => !row.IsRequest && row.CreatedBy == userId),
            WorkOrderGroup.AllMine => rows.Where(row => row.CreatedBy == userId || mine.Any(id => id == row.AssigneeId)
                || context.TeamMembers.Any(member =>
                    member.TeamId == row.TeamId && mine.Contains(member.MembershipId))
                || context.DepartmentMembers.Any(member =>
                    member.DepartmentId == row.DepartmentId && mine.Contains(member.MembershipId))),
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, null),
        };
    }

    private IQueryable<Guid> MembershipsOf(Guid userId) =>
        context.Memberships.Where(member => member.UserId == userId).Select(member => member.Id);

    internal async Task<IReadOnlyList<WorkOrderItem>> ToItemsAsync(
        List<WorkOrder> rows, CancellationToken cancellationToken)
    {
        var assetIds = rows.Select(row => row.AssetId).ToList();
        var assets = await context.Assets.Where(row => assetIds.Contains(row.Id))
            .Select(row => new AssetReference(row.Id, row.Code, row.Name, row.SampleSetId != null))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var teamIds = rows.Select(row => row.TeamId).ToList();
        var teams = await context.Teams.Where(row => teamIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var departmentIds = rows.Select(row => row.DepartmentId).ToList();
        var departments = await context.Departments.Where(row => departmentIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var facilityIds = rows.Select(row => row.FacilityId).ToList();
        var zones = await context.Facilities.Where(row => facilityIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.TimeZone, cancellationToken);
        var members = (await people.ReadAsync(
            [.. rows.Select(row => row.AssigneeId).OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        var paths = await locations.PathAsync(
            [.. rows.Select(row => row.LocationId ?? row.FacilityId).Distinct()], cancellationToken);
        var ids = rows.Select(row => row.Id).ToList();
        var due = await measures.WithDue(context.WorkOrders.Where(row => ids.Contains(row.Id)))
            .Select(row => new { row.Work.Id, row.DueAt, row.StoppedAt })
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var typeIds = rows.Select(row => row.WorkTypeId).ToList();
        var types = await context.WorkTypes.Where(row => typeIds.Contains(row.Id))
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var creatorIds = rows.Select(row => row.CreatedBy).ToList();
        var creators = await context.MemberProfiles.Where(row => creatorIds.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
        var fromFindings = (await context.Findings
            .Where(row => row.CorrectiveWorkOrderId != null && ids.Contains(row.CorrectiveWorkOrderId.Value))
            .Select(row => row.CorrectiveWorkOrderId).ToListAsync(cancellationToken)).ToHashSet();
        var now = clock.GetUtcNow();
        // Rounded down, so that work is late here from the same moment on as in the figure of the late work.
        int? RemainingOf(WorkOrder row) => due[row.Id] is { DueAt: { } dueAt } times && WorkMeasures.IsOpen(row.Status)
            ? (int)Math.Floor((dueAt - (times.StoppedAt ?? now)).TotalMinutes)
            : null;
        WorkSource? SourceOf(WorkOrder row) => row.TemplateId is not null ? WorkSource.Template
            : fromFindings.Contains(row.Id) ? WorkSource.Event : null;
        return
        [
            .. rows.Select(row => new WorkOrderItem(
                row.Id, row.Number, row.IsRequest, row.Status, row.Priority, row.Title,
                [.. paths[row.LocationId ?? row.FacilityId].Select(step => step.Name)],
                row.AssetId is { } assetId ? assets[assetId] : null,
                row.AssigneeId is { } assigneeId ? members.GetValueOrDefault(assigneeId) : null,
                row.TeamId is { } teamId ? teams[teamId]
                    : row.DepartmentId is { } departmentId ? departments[departmentId] : null,
                due[row.Id].DueAt, zones[row.FacilityId], row.CreatedAt, row.FacilityId, types[row.WorkTypeId],
                creators.GetValueOrDefault(row.CreatedBy), row.EstimateMinutes, SourceOf(row), RemainingOf(row),
                row.Version, row.SampleSetId != null)),
        ];
    }
}
