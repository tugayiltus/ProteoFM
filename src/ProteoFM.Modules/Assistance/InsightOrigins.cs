using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Translations;

namespace ProteoFM.Modules.Assistance;

/// <summary>Tells whether the data of a run is sensitive, before it is sent and again after the answer (ADR-0085).</summary>
public sealed class InsightOrigins(ProteoDbContext context, TranslationSources sensitivity)
{
    /// <summary>
    /// Tells whether nothing sensitive is in it. A work that is gone cannot be judged any more, so it counts as sensitive.
    /// </summary>
    internal async Task<bool> IsOpenAsync(
        IReadOnlyCollection<Guid> workIds, Guid? inspectionId, CancellationToken cancellationToken)
    {
        var works = context.WorkOrders.Where(work => workIds.Contains(work.Id));
        if (await works.CountAsync(cancellationToken) != workIds.Count
            || await sensitivity.IsAnySensitiveAsync(works, cancellationToken))
        {
            return false;
        }

        if (inspectionId is null)
        {
            return true;
        }

        var procedureId = await context.Inspections.Where(row => row.Id == inspectionId)
            .Join(context.PublishedProcedures, row => row.ProcedureVersionId, version => version.Id,
                (_, version) => version.ProcedureId)
            .SingleAsync(cancellationToken);
        return !await sensitivity.IsProcedureSensitiveAsync(procedureId, cancellationToken);
    }
}
