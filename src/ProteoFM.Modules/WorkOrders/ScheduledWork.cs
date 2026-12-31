using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="LocationId">Null means directly in the site.</param>
internal sealed record WorkPlace(Guid FacilityId, Guid? LocationId);

/// <summary>What a rule or a plan says about the work it makes.</summary>
/// <param name="TeamId">Left out when the team is not active in the site of the work.</param>
/// <param name="CreatedBy">Who set the rule or published the plan.</param>
/// <param name="KeepsCategory">
/// Whether a category out of use stays on the work. Work that is made because of other work says something about it, so it
/// keeps the category, and both are hidden together when the category becomes sensitive later. A sensitive category always
/// stays.
/// </param>
/// <param name="ProcedureVersionId">Any version of the procedure. The work gets the newest one.</param>
/// <param name="ProcedureId">The procedure of a plan, which names no version. The work gets the newest one.</param>
internal sealed record WorkTemplate(
    Guid TenantId, Guid? AssetId, Guid? CategoryId, Guid WorkTypeId, WorkPriority Priority, string Title,
    string Description, int? EstimateMinutes, DateTimeOffset? DueAt, Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId,
    Guid? RecursFromId, Guid CreatedBy, bool KeepsCategory, Guid? TemplateId = null, Guid? ProcedureVersionId = null,
    Guid? ProcedureId = null);

/// <summary>Makes the work whose time has come, for repeated work and for maintenance.</summary>
public sealed class ScheduledWork(
    ProteoDbContext context, AssignmentRules assignments, WorkOrderNumbers numbers, SlaClock slaClock, Notifier notifier,
    TimeProvider clock)
{
    /// <returns>Null when the asset, its place or its site is out of use.</returns>
    internal async Task<WorkPlace?> FindPlaceAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var place = await context.Assets.Where(row => row.Id == assetId && row.IsActive)
            .Select(row => new WorkPlace(row.FacilityId, row.LocationId)).SingleOrDefaultAsync(cancellationToken);
        return place is not null && await IsUsableAsync(place, cancellationToken) ? place : null;
    }

    /// <returns>Null when the location or its site is out of use.</returns>
    internal async Task<WorkPlace?> FindPlaceAtAsync(Guid locationId, CancellationToken cancellationToken)
    {
        var place = await context.Locations.Where(row => row.Id == locationId)
            .Select(row => new WorkPlace(row.FacilityId, row.Id)).SingleOrDefaultAsync(cancellationToken);
        return place is not null && await IsUsableAsync(place, cancellationToken) ? place : null;
    }

    internal async Task<bool> IsUsableAsync(WorkPlace place, CancellationToken cancellationToken) =>
        await context.Facilities.AnyAsync(row => row.Id == place.FacilityId && row.IsActive, cancellationToken)
        && (place.LocationId is not { } locationId || await context.Locations.AnyAsync(
            row => row.Id == locationId && row.IsActive, cancellationToken));

    /// <summary>
    /// Whoever can no longer do the work is left out, and so is a category out of use. A work type stays, because work
    /// needs one. A sensitive category stays too: without it, the new work would be open to everybody.
    /// </summary>
    internal async Task<WorkOrder> MakeAsync(
        WorkTemplate template, WorkPlace place, CancellationToken cancellationToken)
    {
        await context.ShareCategoryAsync(template.CategoryId, cancellationToken);
        var isSensitive = await context.IsSensitiveAsync(template.CategoryId, cancellationToken);
        var assigneeId = await assignments.TechniciansOf(place.FacilityId, new(template.WorkTypeId, template.CategoryId))
            .Where(member => member.Id == template.AssigneeId).Select(member => (Guid?)member.Id)
            .SingleOrDefaultAsync(cancellationToken);
        var teamId = await context.Teams
            .Where(team => team.Id == template.TeamId && team.FacilityId == place.FacilityId && team.IsActive
                && (!isSensitive || context.RequestCategoryTeams.Any(
                    link => link.CategoryId == template.CategoryId && link.TeamId == team.Id)))
            .Select(team => (Guid?)team.Id).SingleOrDefaultAsync(cancellationToken);
        var departmentId = await context.Departments
            .Where(department => department.Id == template.DepartmentId && department.IsActive && !isSensitive)
            .Select(department => (Guid?)department.Id).SingleOrDefaultAsync(cancellationToken);
        var categoryId = await context.RequestCategories
            .Where(category => category.Id == template.CategoryId && (category.IsActive || isSensitive || template.KeepsCategory))
            .Select(category => (Guid?)category.Id).SingleOrDefaultAsync(cancellationToken);

        // Work that is new asks the newest questions. The worker reads no other column of the versions.
        var procedureVersionId = await context.PublishedProcedures
            .Where(version => version.ProcedureId == template.ProcedureId || context.PublishedProcedures.Any(
                bound => bound.Id == template.ProcedureVersionId && bound.ProcedureId == version.ProcedureId))
            .OrderByDescending(version => version.Number).Select(version => (Guid?)version.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var fieldRuleVersionId = await context.NewestFieldRulesAsync(template.WorkTypeId, cancellationToken);

        // Last, because everybody else who needs a number waits from here on.
        var (year, sequence) = await numbers.TakeAsync(template.TenantId, cancellationToken);
        var made = new WorkOrder
        {
            Id = Guid.CreateVersion7(),
            TenantId = template.TenantId,
            Year = year,
            Sequence = sequence,
            IsRequest = false,
            RecursFromId = template.RecursFromId,
            TemplateId = template.TemplateId,
            ProcedureVersionId = procedureVersionId,
            FieldRuleVersionId = fieldRuleVersionId,
            Status = WorkOrderRules.StatusFor(assigneeId),
            FacilityId = place.FacilityId,
            LocationId = place.LocationId,
            AssetId = template.AssetId,
            CategoryId = categoryId,
            WorkTypeId = template.WorkTypeId,
            Priority = template.Priority,
            Title = template.Title,
            Description = template.Description,
            DueAt = template.DueAt,
            EstimateMinutes = template.EstimateMinutes,
            AssigneeId = assigneeId,
            TeamId = teamId,
            DepartmentId = departmentId,
            CreatedBy = template.CreatedBy,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(made);
        await context.CopyMaterialsAsync(made, made.TemplateId, template.CreatedBy, made.CreatedAt, cancellationToken);
        await slaClock.StartAsync(made, isReopened: false, cancellationToken);
        await notifier.NotifyFirstAssigneeAsync(made, null, cancellationToken);
        return made;
    }
}
