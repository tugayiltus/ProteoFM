using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Quality;

/// <summary>
/// Opens the case for a batch, in the transaction that takes the inspection. The database keeps one case for one
/// inspection. A hand-in never fails because of it.
/// </summary>
public sealed class HoldOpening(
    ProteoDbContext context, CorrectiveWork correctiveWork, EventRecorder events, TimeProvider clock)
{
    /// <param name="inspection">The inspection that was handed in.</param>
    /// <param name="form">Its answers, which name the product and the batch.</param>
    /// <param name="findings">What it brought up.</param>
    /// <param name="userId">Who handed it in.</param>
    internal async Task OpenAsync(
        Inspection inspection, InspectionForm form, IReadOnlyCollection<Finding> findings, Guid userId,
        CancellationToken cancellationToken)
    {
        if (findings.Count == 0)
        {
            return;
        }

        var rule = await context.HoldRules.AsNoTracking().SingleOrDefaultAsync(
            row => context.PublishedProcedures.Any(
                version => version.Id == inspection.ProcedureVersionId && version.ProcedureId == row.ProcedureId),
            cancellationToken);
        Finding[] triggers = rule?.Trigger switch
        {
            AutomaticWork.EveryFailure => [.. findings],
            AutomaticWork.CriticalOnly => [.. findings.Where(finding => finding.IsCriticalQuestion)],
            _ => [],
        };
        if (triggers.Length == 0)
        {
            return;
        }

        // In a round of cleaning, one work already follows from all of them (ADR-0053).
        foreach (var finding in triggers.Where(
            finding => finding.CorrectiveWorkOrderId is null && finding.OriginWorkOrderId is null))
        {
            await correctiveWork.TryMakeAsync(finding, rule!.ChangedBy, cancellationToken);
        }

        var product = TextOf(form, rule!.ProductFieldId);
        var batch = TextOf(form, rule.BatchFieldId);
        var isolation = await correctiveWork.MakeIsolationAsync(
            triggers[0], rule.IsolationTitle, DescriptionOf(rule.IsolationTitle, product, batch, triggers), rule.ChangedBy,
            cancellationToken);
        var hold = new QualityHold
        {
            Id = Guid.CreateVersion7(),
            TenantId = inspection.TenantId,
            FacilityId = inspection.FacilityId,
            InspectionId = inspection.Id,
            Product = product,
            Batch = batch,
            IsolationWorkOrderId = isolation,
            OpenedAt = clock.GetUtcNow(),
        };
        context.Add(hold);
        events.Audit(
            "quality_hold.opened", QualityHold.Subject, hold.Id, userId,
            new { InspectionId = inspection.Id, WorkOrderId = isolation });
    }

    /// <summary>Only words that people of the organization wrote, so it needs no language.</summary>
    private static string DescriptionOf(string title, string? product, string? batch, IEnumerable<Finding> triggers)
    {
        var text = string.Join('\n', new[] { title, product, batch }.Concat(triggers.Select(finding => finding.Title))
            .Where(line => line is not null));
        if (text.Length <= Lengths.Description)
        {
            return text;
        }

        var end = char.IsHighSurrogate(text[Lengths.Description - 1]) ? Lengths.Description - 1 : Lengths.Description;
        return text[..end];
    }

    /// <summary>An answer to a question that is hidden does not count.</summary>
    private static string? TextOf(InspectionForm form, Guid? fieldId) =>
        fieldId is { } id && form.IsVisible(id)
            ? form.Given.OfType<TextAnswer>().SingleOrDefault(answer => answer.FieldId == id)?.Value
            : null;
}
