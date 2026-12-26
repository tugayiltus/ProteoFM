using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Finds the version of a procedure that new work gets.</summary>
public sealed class ProcedureVersions(ProteoDbContext context)
{
    /// <summary>The version for new work, or none. A template brings its procedure along.</summary>
    /// <param name="templateId">The template that filled the form.</param>
    /// <param name="choice">Names the procedure without a template, or an older version of the one of the template.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    internal async Task<Guid?> ForNewWorkAsync(
        Guid? templateId, ProcedureChoice? choice, CancellationToken cancellationToken)
    {
        if (templateId is not null)
        {
            var template = await FindTemplateAsync(templateId.Value, cancellationToken);
            if (template.ProcedureId is { } own)
            {
                choice ??= new ProcedureChoice(own);
                if (choice.ProcedureId != own)
                {
                    throw WorkOrderRefusals.WrongTarget("procedure");
                }
            }
        }

        return choice is null ? null : await ChooseAsync(choice, cancellationToken);
    }

    internal async Task<WorkOrderTemplate> FindTemplateAsync(Guid id, CancellationToken cancellationToken) =>
        await context.WorkOrderTemplates.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id && row.IsActive, cancellationToken)
        ?? throw WorkOrderRefusals.WrongTarget("templateId");

    internal async Task<Guid> ChooseAsync(ProcedureChoice choice, CancellationToken cancellationToken)
    {
        var found = await context.PublishedProcedures
            .Where(row => row.ProcedureId == choice.ProcedureId && (choice.Number == null || row.Number == choice.Number))
            .OrderByDescending(row => row.Number)
            .Select(row => new
            {
                row.Id,
                IsActive = context.Procedures.Any(procedure => procedure.Id == row.ProcedureId && procedure.IsActive),
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw WorkOrderRefusals.WrongTarget("procedure");
        return found.IsActive ? found.Id : throw new RejectedException(RejectionKind.Conflict, "procedure.archived");
    }

    /// <summary>What people read about a version.</summary>
    internal Task<BoundProcedure?> DescribeAsync(Guid? versionId, CancellationToken cancellationToken) =>
        context.PublishedProcedures.Where(row => row.Id == versionId)
            .Select(row => new BoundProcedure(row.ProcedureId, row.Number, row.Title))
            .SingleOrDefaultAsync(cancellationToken);
}
