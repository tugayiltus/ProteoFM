using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>New work that somebody else does for a main work, at the same place and asset.</summary>
/// <param name="Version">The version of the main work that the person saw.</param>
/// <param name="Assignment">A team, a department or a person is named.</param>
/// <param name="Diagnosis">What was found. It becomes the description of the new work.</param>
/// <param name="Reason">Why somebody else has to do it.</param>
/// <param name="IsRequired">The main work cannot be delivered before this one is finished.</param>
public sealed record NewDependentWork(
    [property: JsonRequired] int Version, string Title, [property: JsonRequired] Guid WorkTypeId,
    [property: JsonRequired] WorkPriority Priority, Assignment? Assignment, DateTimeOffset? DueAt, string Diagnosis,
    string Reason, [property: JsonRequired] bool IsRequired);

/// <summary>Work that is there already and becomes a dependent one.</summary>
/// <param name="Version">The version of the main work that the person saw.</param>
public sealed record DependentWorkLink(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid WorkOrderId, string Diagnosis, string Reason,
    [property: JsonRequired] bool IsRequired);

/// <summary>What everybody who sees one side of a link reads about the other side.</summary>
/// <param name="Details">Null when the person may not open the other work.</param>
public sealed record LinkedWork(string Number, WorkOrderStatus Status, string? TeamName, LinkedWorkDetails? Details);

/// <param name="WorkOrderId">The other side of the link.</param>
/// <param name="AssigneeName">Null when nobody has the work, or the person is not a member any more.</param>
public sealed record LinkedWorkDetails(
    Guid WorkOrderId, string Title, string? AssigneeName, DateTimeOffset? DueAt, bool IsRequired, string Diagnosis,
    string Reason, DateTimeOffset LinkedAt);

/// <param name="Version">The present version of the work itself.</param>
/// <param name="Main">The work that it was opened for.</param>
/// <param name="Dependents">The oldest first.</param>
public sealed record WorkLinks(
    Guid WorkOrderId, int Version, LinkedWork? Main, IReadOnlyList<LinkedWork> Dependents, bool CanAdd, bool CanLink);

/// <summary>Opens work for another team out of present work, and keeps the two together.</summary>
public sealed class DependentWork(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, PlaceRules places,
    AssignmentRules assignments, ScheduledWork works, PersonDirectory people, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    public Task<WorkLinks> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
                await DescribeAsync(await reader.FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);
    }

    /// <summary>
    /// The teams that can get work out of this one. Whoever may open such work sees their names here, also without the
    /// right to the list of teams.
    /// </summary>
    public Task<Page<NamedReference>> ListTeamsAsync(
        ActiveSession active, Guid mainId, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var main = await reader.FindAsync(grants, active.UserId, mainId, token);
            if (!await MayAddAsync(main, grants, active.UserId, token))
            {
                throw Forbidden();
            }

            var categoryId = await context.SensitiveCategoryOfAsync(main, token);
            var rows = context.Teams.Where(team => team.FacilityId == main.FacilityId && team.IsActive
                && (categoryId == null || context.RequestCategoryTeams.Any(
                    link => link.CategoryId == categoryId && link.TeamId == team.Id)));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(team => EF.Functions.ILike(
                    team.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByText(team => team.Name, active.Language).ThenBy(team => team.Id)
                .Skip(page.Offset).Take(page.Size).Select(team => new NamedReference(team.Id, team.Name))
                .ToListAsync(token);
            return new Page<NamedReference>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The technician of the main work does this, or a planner.</summary>
    /// <returns>The id of the new work, and the links of the main work.</returns>
    public Task<(Guid Id, WorkLinks Links)> OpenAsync(
        ActiveSession active, Guid mainId, NewDependentWork request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = WorkOrderService.ErrorsOf(request.Title, request.Diagnosis, estimate: null);
        if (errors.Remove("description", out var diagnosis))
        {
            errors["diagnosis"] = diagnosis;
        }

        errors.CheckText("reason", request.Reason, Lengths.Reason);
        if (!Enum.IsDefined(request.Priority))
        {
            errors["priority"] = ["not_supported"];
        }

        if (request.Assignment is not { } assignment
            || (assignment.AssigneeId ?? assignment.TeamId ?? assignment.DepartmentId) is null)
        {
            errors["assignment"] = ["required"];
            assignment = new Assignment(null, null, null);
        }

        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, mainId, request.Version, key, async (main, grants, token) =>
        {
            if (!await MayAddAsync(main, grants, active.UserId, token))
            {
                throw Forbidden();
            }

            WorkOrderRefusals.RefuseSample(main);
            var place = await places.FindAsync(main, main.LocationId, main.AssetId, token);
            if (!await context.WorkTypes.AnyAsync(type => type.Id == request.WorkTypeId && type.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("workTypeId");
            }

            await context.RequireWorkTypeAsync(active.UserId, request.WorkTypeId, token);
            await context.ShareCategoryAsync(main.CategoryId, token);
            await assignments.RequireAsync(
                assignment, main.FacilityId, new(request.WorkTypeId, main.CategoryId), token);
            var made = await works.MakeAsync(
                new WorkTemplate(
                    main.TenantId, main.AssetId, main.CategoryId, request.WorkTypeId, request.Priority, request.Title.Trim(),
                    request.Diagnosis.Trim(), EstimateMinutes: null, request.DueAt?.ToUniversalTime(), assignment.AssigneeId,
                    assignment.TeamId, assignment.DepartmentId, RecursFromId: null, active.UserId, KeepsCategory: true),
                new WorkPlace(main.FacilityId, place), token);
            events.Audit("work_order.created", WorkOrder.Subject, made.Id, active.UserId, assignment);
            Link(main, made.Id, isOpened: true, request.IsRequired, request.Diagnosis, request.Reason, active.UserId);
            idempotency.Complete(key, $"{collection}/{made.Id}");
            return made.Id;
        }, cancellationToken);
    }

    /// <summary>A planner does this. Work that has a main work already, or that stands above it, is refused.</summary>
    public async Task<WorkLinks> LinkAsync(
        ActiveSession active, Guid mainId, DependentWorkLink request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("diagnosis", request.Diagnosis, Lengths.Description);
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        var (_, links) = await ChangeAsync(active, mainId, request.Version, key, async (main, grants, token) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, main.FacilityId))
            {
                throw Forbidden();
            }

            WorkOrderRefusals.RefuseSample(main);
            var other = await context.WorkOrders.AsNoTracking().Within(context, active.UserId).SingleOrDefaultAsync(
                work => work.Id == request.WorkOrderId && work.FacilityId == main.FacilityId, token);
            if (other is null || !WorkOrderRules.Allows(other.Status, WorkOrderAction.AddDependent))
            {
                throw WorkOrderRefusals.WrongTarget("workOrderId");
            }

            WorkOrderRefusals.RefuseSample(other);
            await RequireNoCircleAsync(main.Id, other.Id, token);
            if (await context.WorkOrderDependencies.AnyAsync(row => row.WorkOrderId == other.Id, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "work_order.has_main");
            }

            Link(main, other.Id, isOpened: false, request.IsRequired, request.Diagnosis, request.Reason, active.UserId);
            idempotency.Complete(key, $"{collection}/{main.Id}");
            return other.Id;
        }, cancellationToken);
        return links;
    }

    private static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>Everybody who links in an organization waits here, so that two links together cannot close a circle.</summary>
    private Task<(Guid Id, WorkLinks Links)> ChangeAsync(
        ActiveSession active, Guid mainId, int version, WriteKey? key,
        Func<WorkOrder, IReadOnlyCollection<AccessGrant>, CancellationToken, Task<Guid>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({$"work-dependencies:{active.TenantId}"}, 0))", token);
            await context.LockWorkOrderAsync(mainId, token);
            var main = await reader.FindAsync(grants, active.UserId, mainId, token);
            if (!WorkOrderRules.Allows(main.Status, WorkOrderAction.AddDependent))
            {
                throw WorkOrderRefusals.WrongStatus();
            }

            if (main.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            var id = await change(main, grants, token);
            main.Version++;
            await context.SaveOrRejectAsync("version.conflict", token);
            return (id, await DescribeAsync(main, grants, active.UserId, token));
        }, cancellationToken);

    /// <summary>Writes the link. The caller holds the main work and has checked both.</summary>
    internal void Link(
        WorkOrder main, Guid dependentId, bool isOpened, bool isRequired, string diagnosis, string reason, Guid userId)
    {
        context.Add(new WorkOrderDependency
        {
            TenantId = main.TenantId,
            WorkOrderId = dependentId,
            MainWorkOrderId = main.Id,
            FacilityId = main.FacilityId,
            IsRequired = isRequired,
            IsOpened = isOpened,
            Diagnosis = diagnosis.Trim(),
            Reason = reason.Trim(),
            CreatedBy = userId,
            CreatedAt = clock.GetUtcNow(),
        });
        events.Audit(
            "work_order.dependent_added", WorkOrder.Subject, main.Id, userId,
            new { DependentId = dependentId, IsRequired = isRequired });
    }

    /// <summary>Walks up from the main work. Each work has one main work, so there is one way to the top.</summary>
    private async Task RequireNoCircleAsync(Guid mainId, Guid dependentId, CancellationToken cancellationToken)
    {
        Guid? above = mainId;
        while (above is { } id)
        {
            if (id == dependentId)
            {
                throw new RejectedException(RejectionKind.Conflict, "work_order.dependency_circle");
            }

            above = await context.WorkOrderDependencies.Where(row => row.WorkOrderId == id)
                .Select(row => (Guid?)row.MainWorkOrderId).SingleOrDefaultAsync(cancellationToken);
        }
    }

    private async Task<bool> MayAddAsync(
        WorkOrder main, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, main.FacilityId)
        || await reader.IsWorkerAsync(main, grants, userId, cancellationToken);

    private async Task<WorkLinks> DescribeAsync(
        WorkOrder row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var links = await context.WorkOrderDependencies.AsNoTracking()
            .Where(link => link.WorkOrderId == row.Id || link.MainWorkOrderId == row.Id)
            .OrderBy(link => link.CreatedAt).ThenBy(link => link.WorkOrderId).ToListAsync(cancellationToken);
        var otherIds = links.Select(link => OtherOf(link, row.Id)).ToList();

        // Sensitive work is named without its details. Work of a hidden type is not named at all.
        var others = await context.WorkOrders.AsNoTracking().WithinTypes(context, userId)
            .Where(work => otherIds.Contains(work.Id)).ToDictionaryAsync(work => work.Id, cancellationToken);
        links.RemoveAll(link => !others.ContainsKey(OtherOf(link, row.Id)));
        var openable = await reader.Visible(grants, userId).Where(work => otherIds.Contains(work.Id))
            .Select(work => work.Id).ToListAsync(cancellationToken);
        var teamIds = others.Values.Select(work => work.TeamId).ToList();
        var teams = await context.Teams.Where(team => teamIds.Contains(team.Id))
            .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);
        var assignees = others.Values.Where(work => openable.Contains(work.Id)).Select(work => work.AssigneeId);
        var members = (await people.ReadAsync([.. assignees.OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        var shown = links.ConvertAll(link => (Link: link, Shown: Describe(link, others[OtherOf(link, row.Id)])));
        var isOpen = WorkOrderRules.Allows(row.Status, WorkOrderAction.AddDependent) && row.SampleSetId is null;
        return new WorkLinks(
            row.Id, row.Version, shown.Find(entry => entry.Link.WorkOrderId == row.Id).Shown,
            [.. shown.Where(entry => entry.Link.MainWorkOrderId == row.Id).Select(entry => entry.Shown)],
            isOpen && await MayAddAsync(row, grants, userId, cancellationToken),
            isOpen && AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId));

        LinkedWork Describe(WorkOrderDependency link, WorkOrder other) => new(
            other.Number, other.Status, other.TeamId is { } team ? teams[team] : null,
            openable.Contains(other.Id)
                ? new LinkedWorkDetails(
                    other.Id, other.Title, other.AssigneeId is { } assignee ? members.GetValueOrDefault(assignee) : null,
                    other.DueAt, link.IsRequired, link.Diagnosis, link.Reason, link.CreatedAt)
                : null);
    }

    private static Guid OtherOf(WorkOrderDependency link, Guid id) =>
        link.WorkOrderId == id ? link.MainWorkOrderId : link.WorkOrderId;
}
