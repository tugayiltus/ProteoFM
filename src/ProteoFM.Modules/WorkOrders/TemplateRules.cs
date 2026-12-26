using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Checks what a template names, and keeps its links to other templates free of circles.</summary>
public sealed class TemplateRules(ProteoDbContext context)
{
    private const string FollowUps = "followUps";

    /// <summary>A department and a procedure have to be usable, unless the template already has them.</summary>
    internal async Task RequireTargetsAsync(
        WorkOrderTemplate? current, Guid? departmentId, Guid? procedureId, CancellationToken cancellationToken)
    {
        if (departmentId is not null && departmentId != current?.DepartmentId && !await context.Departments.AnyAsync(
            row => row.Id == departmentId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("departmentId");
        }

        if (procedureId is not null && procedureId != current?.ProcedureId && !await context.Procedures.AnyAsync(
            row => row.Id == procedureId && row.IsActive
                && context.PublishedProcedures.Any(version => version.ProcedureId == row.Id), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("procedureId");
        }
    }

    /// <summary>
    /// Replaces the links of a template. Links of one organization are saved one after another, because two saves that do
    /// not see each other could close a circle together.
    /// </summary>
    /// <param name="template">The template with the procedure that it has after the change.</param>
    /// <param name="keepsProcedure">True when the template had this procedure before.</param>
    /// <param name="wanted">All links that the template has after the change.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    internal async Task SetFollowUpsAsync(
        WorkOrderTemplate template, bool keepsProcedure, IReadOnlyCollection<FollowUpChoice> wanted,
        CancellationToken cancellationToken)
    {
        if (wanted.Count > 0)
        {
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({$"template-links:{template.TenantId}"}, 0))",
                cancellationToken);
        }

        var stored = await context.TemplateFollowUps.Where(row => row.TemplateId == template.Id)
            .ToDictionaryAsync(row => row.FieldId, cancellationToken);
        await RequireLinksAsync(template, keepsProcedure ? stored : [], wanted, cancellationToken);
        foreach (var choice in wanted)
        {
            if (stored.Remove(choice.FieldId, out var kept))
            {
                kept.OpensTemplateId = choice.TemplateId;
                continue;
            }

            context.Add(new TemplateFollowUp
            {
                TenantId = template.TenantId,
                TemplateId = template.Id,
                FieldId = choice.FieldId,
                OpensTemplateId = choice.TemplateId,
            });
        }

        context.RemoveRange(stored.Values);
    }

    private async Task RequireLinksAsync(
        WorkOrderTemplate template, Dictionary<Guid, TemplateFollowUp> known, IReadOnlyCollection<FollowUpChoice> wanted,
        CancellationToken cancellationToken)
    {
        if (wanted.Count == 0)
        {
            return;
        }

        if (wanted.DistinctBy(choice => choice.FieldId).Count() != wanted.Count)
        {
            throw WorkOrderRefusals.WrongTarget(FollowUps);
        }

        // A link that is already there stays possible when a newer version left the field out or the target is inactive.
        var fields = await FieldsOfAsync(template.ProcedureId, cancellationToken);
        var added = wanted.Where(choice => known.GetValueOrDefault(choice.FieldId)?.OpensTemplateId != choice.TemplateId)
            .Select(choice => choice.TemplateId).Distinct().ToList();
        if (wanted.Any(choice => !fields.Contains(choice.FieldId) && !known.ContainsKey(choice.FieldId))
            || await context.WorkOrderTemplates.CountAsync(
                row => added.Contains(row.Id) && row.Id != template.Id && row.IsActive, cancellationToken)
                != added.Count(id => id != template.Id))
        {
            throw WorkOrderRefusals.WrongTarget(FollowUps);
        }

        var others = await context.TemplateFollowUps.Where(row => row.TemplateId != template.Id)
            .Select(row => new { row.TemplateId, row.OpensTemplateId }).ToListAsync(cancellationToken);
        var links = others.Select(row => new TemplateLink(row.TemplateId, row.OpensTemplateId))
            .Concat(wanted.Select(choice => new TemplateLink(template.Id, choice.TemplateId)));
        if (!TemplateLinks.FindCircle(links, template.Id).IsEmpty)
        {
            throw new RejectedException(RejectionKind.Conflict, "work_order_template.circle")
            {
                Errors = new Dictionary<string, string[]> { [FollowUps] = ["work_order_template.circle"] },
            };
        }
    }

    /// <summary>The fields that somebody answers, in the newest version. A picture only shows something.</summary>
    private async Task<HashSet<Guid>> FieldsOfAsync(Guid? procedureId, CancellationToken cancellationToken)
    {
        var definition = await context.PublishedProcedures.Where(row => row.ProcedureId == procedureId)
            .OrderByDescending(row => row.Number).Select(row => row.Definition).FirstOrDefaultAsync(cancellationToken);
        return definition is null
            ? []
            : [.. ProcedureJson.Read(definition).Sections.SelectMany(section => section.Fields)
                .Where(field => field is not PictureField).Select(field => field.Id)];
    }
}
