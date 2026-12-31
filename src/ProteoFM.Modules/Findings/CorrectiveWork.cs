using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Findings;

/// <summary>What an alarm of a measurement asks for (ADR-0057).</summary>
/// <param name="Meter">The measurement. Its team is the responsible one.</param>
/// <param name="Title">The title that the limit names.</param>
/// <param name="Priority">How urgent it is.</param>
/// <param name="Description">What was measured.</param>
/// <param name="AuthorId">Who set the limit.</param>
/// <param name="OriginId">The work during which the value was read, or that asked for it.</param>
internal sealed record AlarmOrder(
    Meter Meter, string Title, WorkPriority Priority, string Description, Guid AuthorId, Guid? OriginId);

/// <summary>What the corrective work of a finding would be, before anybody makes it.</summary>
/// <param name="OriginWorkOrderId">The first work of the matter, for a finding of a cleaning round.</param>
/// <param name="Origin">The work that gives the category.</param>
internal sealed record CorrectivePlan(
    Guid TypeId, WorkPlace Place, Guid? AssetId, Guid? OriginWorkOrderId, WorkOrder? Origin, WorkPriority Priority,
    string Title);

/// <summary>
/// Makes the one corrective work of a finding, for the button and for the rule. The caller holds the finding, or has just
/// made it. For a finding of a cleaning round it holds the program too, and takes that first.
/// </summary>
public sealed class CorrectiveWork(
    ProteoDbContext context, ScheduledWork works, DependencyLinks links, Notifier notifier, EventRecorder events)
{
    private const string PreferredType = "corrective";

    /// <summary>
    /// The work that follows a failed item. The template of the work names it for the item, else the rule of the
    /// organization decides. While work from an earlier round of the same work and item is open, that work stays the only
    /// one. The caller holds the work, so two hand-ins cannot both make one. A hand-in never fails because of it.
    /// </summary>
    /// <param name="finding">What failed.</param>
    /// <param name="userId">Who handed the inspection in.</param>
    /// <param name="cancellationToken">Stops it.</param>
    internal async Task FollowAsync(Finding finding, Guid userId, CancellationToken cancellationToken)
    {
        if (!await HasOpenWorkAsync(finding, cancellationToken)
            && !await TryFollowTemplateAsync(finding, userId, cancellationToken))
        {
            await FollowRuleAsync(finding, cancellationToken);
        }
    }

    /// <summary>What the rule of the organization makes.</summary>
    internal async Task FollowRuleAsync(Finding finding, CancellationToken cancellationToken)
    {
        // Only these two columns, because the worker may read no more of the rule.
        var rule = await context.FindingRules.Select(row => new { row.AutomaticWork, row.ChangedBy })
            .SingleOrDefaultAsync(cancellationToken);
        var isWanted = rule?.AutomaticWork switch
        {
            AutomaticWork.EveryFailure => true,
            AutomaticWork.CriticalOnly => finding.IsCriticalQuestion,
            _ => false,
        };
        if (isWanted)
        {
            await TryMakeAsync(finding, rule!.ChangedBy, cancellationToken);
        }
    }

    private Task<bool> HasOpenWorkAsync(Finding finding, CancellationToken cancellationToken) =>
        context.Findings.AnyAsync(
            earlier => earlier.WorkOrderId != null && earlier.WorkOrderId == finding.WorkOrderId
                && earlier.FieldId == finding.FieldId && context.WorkOrders.Any(
                    work => work.Id == earlier.CorrectiveWorkOrderId && work.Status != WorkOrderStatus.Closed
                        && work.Status != WorkOrderStatus.Cancelled && work.Status != WorkOrderStatus.Rejected),
            cancellationToken);

    /// <returns>False when the template of the work names nothing for the item, for a sample, and without a place in use.</returns>
    private async Task<bool> TryFollowTemplateAsync(Finding finding, Guid userId, CancellationToken cancellationToken)
    {
        var origin = await context.WorkOrders.AsNoTracking()
            .SingleOrDefaultAsync(work => work.Id == finding.WorkOrderId, cancellationToken);
        if (origin?.TemplateId is not { } originTemplateId)
        {
            return false;
        }

        var template = await context.WorkOrderTemplates.AsNoTracking().SingleOrDefaultAsync(
            row => row.IsActive && context.TemplateFollowUps.Any(
                link => link.TemplateId == originTemplateId && link.FieldId == finding.FieldId
                    && link.OpensTemplateId == row.Id),
            cancellationToken);
        if (template is null || await IsSampleAsync(finding, cancellationToken)
            || await FindPlaceAsync(finding, cancellationToken) is not { } place)
        {
            return false;
        }

        // The category of the work stays, so that what was hidden stays hidden.
        await context.ShareCategoryAsync(origin.CategoryId, cancellationToken);
        var isSensitive = await context.IsSensitiveAsync(origin.CategoryId, cancellationToken);
        var made = await works.MakeAsync(
            new WorkTemplate(
                finding.TenantId, await FindAssetAsync(finding, cancellationToken), origin.CategoryId, template.WorkTypeId,
                template.Priority, template.Title, template.Description, template.EstimateMinutes, DueAt: null,
                AssigneeId: null, isSensitive ? origin.TeamId : null, template.DepartmentId, RecursFromId: null, userId,
                KeepsCategory: true, template.Id, ProcedureId: template.ProcedureId),
            place, cancellationToken);
        finding.CorrectiveWorkOrderId = made.Id;
        events.Audit("work_order.created", WorkOrder.Subject, made.Id, null, new { finding.InspectionId });
        events.Audit("finding.order_created", Finding.Subject, finding.Id, null, new { WorkOrderId = made.Id });
        if (made.TeamId is null)
        {
            notifier.Notify(
                made, $"followup:{made.Id}", actorUserId: null,
                (await notifier.PlannersOfAsync(made, cancellationToken))
                    .Select(user => new NotificationTarget(user, NotificationKind.Submitted)));
        }

        return true;
    }

    private Task<Guid?> FindAssetAsync(Finding finding, CancellationToken cancellationToken) => context.Assets
        .Where(asset => asset.Id == finding.AssetId && asset.IsActive && asset.FacilityId == finding.FacilityId)
        .Select(asset => (Guid?)asset.Id).SingleOrDefaultAsync(cancellationToken);

    /// <returns>False for a sample, and while the organization has no type of work or the facility is out of use.</returns>
    internal async Task<bool> TryMakeAsync(Finding finding, Guid authorId, CancellationToken cancellationToken)
    {
        if (await IsSampleAsync(finding, cancellationToken)
            || await FindTypeAsync(cancellationToken) is not { } type
            || await FindPlaceAsync(finding, cancellationToken) is not { } place)
        {
            return false;
        }

        await MakeAsync(finding, type, place, authorId, actorUserId: null, cancellationToken);
        return true;
    }

    /// <summary>
    /// The work that sets a held batch apart (ADR-0060). It stands where the finding stands and keeps the category of the
    /// inspected work, so sensitive work stays with its teams.
    /// </summary>
    /// <returns>Null without a type or a place in use, and for sample data.</returns>
    internal async Task<Guid?> MakeIsolationAsync(
        Finding finding, string title, string description, Guid authorId, CancellationToken cancellationToken)
    {
        if (await IsSampleAsync(finding, cancellationToken) || await FindTypeAsync(cancellationToken) is not { } typeId
            || await FindPlaceAsync(finding, cancellationToken) is not { } place)
        {
            return null;
        }

        var origin = await context.WorkOrders.AsNoTracking()
            .SingleOrDefaultAsync(work => work.Id == finding.WorkOrderId, cancellationToken);
        await context.ShareCategoryAsync(origin?.CategoryId, cancellationToken);
        var isSensitive = await context.IsSensitiveAsync(origin?.CategoryId, cancellationToken);
        var made = await works.MakeAsync(
            new WorkTemplate(
                finding.TenantId, AssetId: null, origin?.CategoryId, typeId, WorkPriority.VeryHigh, title, description,
                EstimateMinutes: null, DueAt: null, AssigneeId: null, isSensitive ? origin!.TeamId : null,
                DepartmentId: null, RecursFromId: null, authorId, KeepsCategory: true),
            place, cancellationToken);
        events.Audit("work_order.created", WorkOrder.Subject, made.Id, null, new { finding.InspectionId });
        if (made.TeamId is null)
        {
            notifier.Notify(
                made, $"isolation:{made.Id}", actorUserId: null,
                (await notifier.PlannersOfAsync(made, cancellationToken))
                    .Select(user => new NotificationTarget(user, NotificationKind.Submitted)));
        }

        return made.Id;
    }

    /// <summary>What a planner asks for. The work that is there stays the only one, also when it was cancelled.</summary>
    internal async Task RequireAsync(Finding finding, Guid userId, CancellationToken cancellationToken)
    {
        if (finding.CorrectiveWorkOrderId is not null)
        {
            return;
        }

        await RequireReadyAsync(finding, cancellationToken);
        var (type, place) = await RequirePlaceAsync(finding, userId, cancellationToken);
        finding.OriginWorkOrderId = await FindOriginIdAsync(finding, cancellationToken);
        await MakeAsync(finding, type, place, userId, userId, cancellationToken);
    }

    /// <summary>Refuses a finding that needs no work, and one whose matter has open work.</summary>
    internal async Task RequireReadyAsync(Finding finding, CancellationToken cancellationToken)
    {
        FindingService.RequireOwed(finding);
        if (await context.HasFollowUpAsync(finding, cancellationToken))
        {
            throw CleaningRefusals.WorkExists();
        }

        if (await IsSampleAsync(finding, cancellationToken))
        {
            throw WorkOrderRefusals.SampleNotAllowed();
        }
    }

    /// <summary>Reads what the button would make, with the same refusals, and makes nothing.</summary>
    internal async Task<CorrectivePlan> PlanAsync(Finding finding, Guid userId, CancellationToken cancellationToken)
    {
        await RequireReadyAsync(finding, cancellationToken);
        var (type, place) = await RequirePlaceAsync(finding, userId, cancellationToken);
        var firstId = await FindOriginIdAsync(finding, cancellationToken);
        var originId = finding.WorkOrderId ?? firstId;
        return new CorrectivePlan(
            type, place, await FindAssetAsync(finding, cancellationToken), firstId,
            await context.WorkOrders.AsNoTracking().SingleOrDefaultAsync(work => work.Id == originId, cancellationToken),
            PriorityOf(finding.Severity), FieldChecks.Cut(finding.Title, Lengths.Name));
    }

    private async Task<(Guid TypeId, WorkPlace Place)> RequirePlaceAsync(
        Finding finding, Guid userId, CancellationToken cancellationToken)
    {
        var type = await FindTypeAsync(cancellationToken) ?? throw FindingRefusals.NoWorkType();
        await context.RequireWorkTypeAsync(userId, type, cancellationToken);
        return (type, await FindPlaceAsync(finding, cancellationToken) ?? throw FindingRefusals.WrongTarget("facilityId"));
    }

    /// <summary>
    /// The first work of the matter. The finding can have been closed while that was made, and be open again now.
    /// </summary>
    internal async Task<Guid?> FindOriginIdAsync(Finding finding, CancellationToken cancellationToken) =>
        finding.OriginWorkOrderId is null && finding.LocationId is { } locationId
            && await context.CleaningProgramOfAsync(finding.InspectionId, cancellationToken) is { } programId
            ? await context.FindOriginAsync(programId, locationId, cancellationToken)
            : finding.OriginWorkOrderId;

    /// <summary>Makes this work the only one of the finding. The caller holds the finding and saves.</summary>
    internal async Task TieAsync(
        Finding finding, Guid workOrderId, Guid? actorUserId, CancellationToken cancellationToken)
    {
        finding.CorrectiveWorkOrderId = workOrderId;
        if (finding.OriginWorkOrderId is null)
        {
            await context.ShareFirstWorkAsync(finding, workOrderId, cancellationToken);
        }

        events.Audit(
            "finding.order_created", Finding.Subject, finding.Id, actorUserId, new { WorkOrderId = workOrderId });
    }

    /// <summary>
    /// The corrective work of an alarm. It keeps the category of the work during which the value was read, so nobody else sees
    /// work of a sensitive category, and both works name each other. A reading never fails because of it.
    /// </summary>
    /// <returns>Null when the organization has no active type of work.</returns>
    internal async Task<Guid?> MakeForAlarmAsync(AlarmOrder order, WorkPlace place, CancellationToken cancellationToken)
    {
        if (await FindTypeAsync(cancellationToken) is not { } typeId)
        {
            return null;
        }

        WorkOrder? origin = null;
        if (order.OriginId is { } originId)
        {
            await context.LockWorkOrderAsync(originId, cancellationToken);
            origin = await context.WorkOrders.AsNoTracking().SingleAsync(row => row.Id == originId, cancellationToken);
        }

        await context.ShareCategoryAsync(origin?.CategoryId, cancellationToken);
        var isSensitive = await context.IsSensitiveAsync(origin?.CategoryId, cancellationToken);
        var made = await works.MakeAsync(
            new WorkTemplate(
                order.Meter.TenantId, order.Meter.AssetId, origin?.CategoryId, typeId, order.Priority, order.Title,
                order.Description, EstimateMinutes: null, DueAt: null, AssigneeId: null,
                isSensitive ? origin!.TeamId : order.Meter.ReadingTeamId, DepartmentId: null, RecursFromId: null,
                order.AuthorId, KeepsCategory: true),
            place, cancellationToken);
        events.Audit("work_order.created", WorkOrder.Subject, made.Id, null, new { meterId = order.Meter.Id });
        if (made.TeamId is null)
        {
            // The team of the measurement does not work in this site any more, so a planner has to find another one.
            notifier.Notify(
                made, $"alarm:{made.Id}", actorUserId: null,
                (await notifier.PlannersOfAsync(made, cancellationToken))
                    .Select(user => new NotificationTarget(user, NotificationKind.Submitted)));
        }


        // Work of two sites cannot be linked. The measurement still names both.
        if (origin?.FacilityId == place.FacilityId)
        {
            links.Add(
                origin, made.Id, isOpened: true, isRequired: false, order.Description, order.Title, order.AuthorId);
        }

        return made.Id;
    }

    private static WorkPriority PriorityOf(FindingSeverity severity) => severity switch
    {
        FindingSeverity.Low => WorkPriority.Low,
        FindingSeverity.Medium => WorkPriority.Medium,
        FindingSeverity.High => WorkPriority.High,
        FindingSeverity.Critical => WorkPriority.VeryHigh,
        _ => throw new ArgumentOutOfRangeException(nameof(severity)),
    };

    private async Task MakeAsync(
        Finding finding, Guid typeId, WorkPlace place, Guid authorId, Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var assetId = await FindAssetAsync(finding, cancellationToken);

        // The work about the same matter gives the category, so that what was hidden stays hidden.
        var originId = finding.WorkOrderId ?? finding.OriginWorkOrderId;
        var origin = await context.WorkOrders.AsNoTracking()
            .SingleOrDefaultAsync(work => work.Id == originId, cancellationToken);
        await context.ShareCategoryAsync(origin?.CategoryId, cancellationToken);
        var isSensitive = await context.IsSensitiveAsync(origin?.CategoryId, cancellationToken);

        // A responsible person outside the teams of a sensitive category does not get the work. Its team has it then.
        // A question can be longer than the title of work. The description then has all of it.
        var made = await works.MakeAsync(
            new WorkTemplate(
                finding.TenantId, assetId, origin?.CategoryId, typeId, PriorityOf(finding.Severity),
                FieldChecks.Cut(finding.Title, Lengths.Name),
                finding.Description ?? finding.Title, EstimateMinutes: null, finding.DueAt, finding.ResponsibleId,
                isSensitive ? origin!.TeamId : null, DepartmentId: null, RecursFromId: null, authorId, KeepsCategory: true),
            place, cancellationToken);
        events.Audit("work_order.created", WorkOrder.Subject, made.Id, actorUserId);
        await TieAsync(finding, made.Id, actorUserId, cancellationToken);
    }

    internal Task<Guid?> FindTypeAsync(CancellationToken cancellationToken) => context.WorkTypes
        .Where(type => type.IsActive).OrderBy(type => type.Key != PreferredType).ThenBy(type => type.CreatedAt)
        .ThenBy(type => type.Id).Select(type => (Guid?)type.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>The place of the finding, or its facility when that place is out of use. Null when the facility is.</summary>
    private async Task<WorkPlace?> FindPlaceAsync(Finding finding, CancellationToken cancellationToken)
    {
        var place = new WorkPlace(finding.FacilityId, finding.LocationId);
        if (await works.IsUsableAsync(place, cancellationToken))
        {
            return place;
        }

        place = place with { LocationId = null };
        return await works.IsUsableAsync(place, cancellationToken) ? place : null;
    }

    private async Task<bool> IsSampleAsync(Finding finding, CancellationToken cancellationToken) =>
        await context.WorkOrders.AnyAsync(
            work => work.Id == finding.WorkOrderId && work.SampleSetId != null, cancellationToken)
        || await context.Assets.AnyAsync(
            asset => asset.Id == finding.AssetId && asset.SampleSetId != null, cancellationToken)
        || await context.Facilities.AnyAsync(
            facility => facility.Id == finding.FacilityId && facility.SampleSetId != null, cancellationToken);
}
