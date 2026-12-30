using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>The values of work that a template can fill.</summary>
/// <param name="Team">Work has a team or a department. A template with a department takes the team away.</param>
public sealed record TemplateValues(
    string Description, int? EstimateMinutes, NamedReference? Team, NamedReference? Department, BoundProcedure? Procedure);

/// <summary>What a template would change in a piece of work. Asking for it changes nothing.</summary>
/// <param name="TemplateVersion">Has to come back when the template is applied.</param>
/// <param name="Overwrites">
/// The fields with a value that would be lost: description, estimateMinutes, team, department, procedure. When there is
/// one, the person has to confirm.
/// </param>
/// <param name="Current">The values of the work.</param>
/// <param name="Proposed">The values after the change. An empty field of the template leaves the value of the work.</param>
/// <param name="Version">The version of the work. It has to come back too.</param>
public sealed record TemplateDifference(
    Guid TemplateId, int TemplateVersion, IReadOnlyList<string> Overwrites, TemplateValues Current,
    TemplateValues Proposed, int Version);

/// <summary>Fills work from a template.</summary>
/// <param name="Version">The version of the work that the person has seen.</param>
/// <param name="TemplateVersion">The version of the template that the person has seen.</param>
/// <param name="ProcedureNumber">
/// The number of the procedure version that the comparison proposed. Needed when the template binds a version to the work.
/// </param>
/// <param name="IsConfirmed">True when the person has seen what is overwritten and wants it.</param>
public sealed record TemplateApplication(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid TemplateId,
    [property: JsonRequired] int TemplateVersion, int? ProcedureNumber = null, bool IsConfirmed = false);

/// <summary>Fills existing work from a template, and never replaces a value without being told to.</summary>
public sealed class TemplateFilling(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, WorkOrderService workOrders,
    ProcedureVersions versions, AssignmentRules assignments, EventRecorder events, TimeProvider clock)
{
    public Task<TemplateDifference> CompareAsync(
        ActiveSession active, Guid id, Guid templateId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await reader.FindAsync(grants, active.UserId, id, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            row.RequireNotBegun();
            var template = await versions.FindTemplateAsync(templateId, token);
            var before = Filling.Of(row);
            var after = await FillAsync(before, template, row, token);
            return new TemplateDifference(
                template.Id, template.Version, before.LostIn(after), await DescribeAsync(before, token),
                await DescribeAsync(after, token), row.Version);
        }, cancellationToken);
    }

    public Task<WorkOrderDetails> ApplyAsync(
        ActiveSession active, Guid id, TemplateApplication application, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(application);
        return workOrders.ChangeAsync(
            active, id, application.Version, WorkOrderAction.BindProcedure, key, location, async (row, token) =>
        {
            row.RequireNotBegun();
            var template = await versions.FindTemplateAsync(application.TemplateId, token);
            if (template.Version != application.TemplateVersion)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            var before = Filling.Of(row);
            var after = await FillAsync(before, template, row, token);
            if (after.ProcedureVersionId != before.ProcedureVersionId
                && (await versions.DescribeAsync(after.ProcedureVersionId, token))?.Number != application.ProcedureNumber)
            {
                // A newer version was published after the person had seen the comparison.
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (!application.IsConfirmed && before.LostIn(after) is { Count: > 0 } lost)
            {
                throw WorkOrderRefusals.Overwrites(lost);
            }

            row.Description = after.Description;
            row.EstimateMinutes = after.EstimateMinutes;
            row.TeamId = after.TeamId;
            row.DepartmentId = after.DepartmentId;
            row.ProcedureVersionId = after.ProcedureVersionId;
            if (template.ProcedureId is not null || after.ProcedureVersionId is null)
            {
                // The links to follow-up templates hang on the template that brought the procedure.
                row.TemplateId = template.Id;
            }

            await context.CopyMaterialsAsync(row, template.Id, active.UserId, clock.GetUtcNow(), token);

            events.Audit("work_order.template_applied", WorkOrder.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>The values after the change. Work that already follows the procedure of the template keeps its version.</summary>
    private async Task<Filling> FillAsync(
        Filling before, WorkOrderTemplate template, WorkOrder work, CancellationToken cancellationToken)
    {
        if (template.DepartmentId is { } departmentId && departmentId != before.DepartmentId)
        {
            await assignments.RequireAsync(
                new Assignment(null, null, departmentId), work.FacilityId, WorkKind.Of(work), cancellationToken);
        }

        var keeps = template.ProcedureId is null || await context.PublishedProcedures.AnyAsync(
            row => row.Id == before.ProcedureVersionId && row.ProcedureId == template.ProcedureId, cancellationToken);
        return new Filling(
            template.Description, template.EstimateMinutes ?? before.EstimateMinutes,
            template.DepartmentId is null ? before.TeamId : null, template.DepartmentId ?? before.DepartmentId,
            keeps ? before.ProcedureVersionId
                : await versions.ChooseAsync(new ProcedureChoice(template.ProcedureId!.Value), cancellationToken));
    }

    private async Task<TemplateValues> DescribeAsync(Filling filling, CancellationToken cancellationToken) => new(
        filling.Description, filling.EstimateMinutes,
        await context.Teams.Where(row => row.Id == filling.TeamId)
            .Select(row => new NamedReference(row.Id, row.Name)).SingleOrDefaultAsync(cancellationToken),
        await context.Departments.Where(row => row.Id == filling.DepartmentId)
            .Select(row => new NamedReference(row.Id, row.Name)).SingleOrDefaultAsync(cancellationToken),
        await versions.DescribeAsync(filling.ProcedureVersionId, cancellationToken));

    private sealed record Filling(
        string Description, int? EstimateMinutes, Guid? TeamId, Guid? DepartmentId, Guid? ProcedureVersionId)
    {
        public static Filling Of(WorkOrder work) => new(
            work.Description, work.EstimateMinutes, work.TeamId, work.DepartmentId, work.ProcedureVersionId);

        /// <summary>The fields with a value that the other filling does not have any more.</summary>
        public IReadOnlyList<string> LostIn(Filling after)
        {
            (string Field, bool IsLost)[] fields =
            [
                ("description", Description != after.Description),
                ("estimateMinutes", EstimateMinutes is not null && EstimateMinutes != after.EstimateMinutes),
                ("team", TeamId is not null && TeamId != after.TeamId),
                ("department", DepartmentId is not null && DepartmentId != after.DepartmentId),
                ("procedure", ProcedureVersionId is not null && ProcedureVersionId != after.ProcedureVersionId),
            ];
            return [.. fields.Where(field => field.IsLost).Select(field => field.Field)];
        }
    }
}
