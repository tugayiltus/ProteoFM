using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <summary>The view of what inspections found, and how long it took to put it right (ADR-0078).</summary>
public sealed class OperationInspectionViews(
    ProteoDbContext context, InspectionReader inspections, InspectionForms forms, FindingReader findings,
    WorkOrderReader works)
{
    /// <summary>How many forms are read at once.</summary>
    private const int FormBatch = 200;

    private const int Hundred = 100;

    /// <summary>
    /// The inspections that were handed in during the period, as far as this reader may open them. The view says how many
    /// signatures count. Who signed, and the signature itself, stay at the inspection with its own rules.
    /// </summary>
    internal async Task<OperationSheet> AnswersAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var rows = await ReadHandedInAsync(question, cancellationToken);
        var results = await ReadResultsAsync(question, rows, cancellationToken);
        var titles = await ReadTitlesAsync(rows, cancellationToken);
        var assetIds = rows.Select(row => row.AssetId).OfType<Guid>().Distinct().ToList();
        var assets = await context.Assets.Where(row => assetIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var workIds = rows.Select(row => row.WorkOrderId).OfType<Guid>().Distinct().ToList();
        var numbers = (await works.Visible(question.Grants, question.UserId).Where(row => workIds.Contains(row.Id))
            .ToListAsync(cancellationToken)).ToDictionary(row => row.Id, row => row.Number);

        Dictionary<OperationColumnId, OperationFigure> FiguresOf(IReadOnlyCollection<InspectionOutcome> part)
        {
            var (answered, applicable) = (part.Sum(row => row.Answered), part.Sum(row => row.Applicable));
            decimal[] corrections = [.. part.SelectMany(row => row.Corrections)];
            return new()
            {
                [OperationColumnId.Answered] = OperationFigure.Number(answered),
                [OperationColumnId.AnsweredRate] = OperationFigure.Number(
                    applicable == 0 ? null : decimal.Round((decimal)answered * Hundred / applicable, 1), OperationGap.NoSamples),
                [OperationColumnId.CriticalFailures] = OperationFigure.Number(part.Sum(row => row.CriticalFailures)),
                [OperationColumnId.FindingCount] = OperationFigure.Number(part.Sum(row => row.Findings)),
                [OperationColumnId.Corrected] = OperationFigure.Number(corrections.Length),
                [OperationColumnId.CorrectionMinutes] = OperationFigure.Number(
                    OperationTime.Median(corrections), OperationGap.NoSamples),
                [OperationColumnId.Signatures] = OperationFigure.Number(part.Sum(row => row.Signatures)),
                [OperationColumnId.Works] = OperationFigure.Count(
                    part.Select(row => row.WorkOrderId).OfType<Guid>().Where(numbers.ContainsKey)),
            };
        }

        return new OperationSheet(
            [
                .. rows.Select(row =>
                {
                    var workId = row.WorkOrderId is { } id && numbers.ContainsKey(id) ? row.WorkOrderId : null;
                    return new OperationLine(row.Id.ToString(), new Dictionary<OperationColumnId, OperationFigure>(
                        FiguresOf([results[row.Id]]))
                    {
                        [OperationColumnId.HandedInAt] = OperationFigure.Of(row.HandedInAt),
                        [OperationColumnId.Title] = OperationFigure.Of(titles[row.ProcedureVersionId]),
                        [OperationColumnId.Site] = OperationFigure.Of(question.Sites[row.FacilityId].Name),
                        [OperationColumnId.Asset] = OperationFigure.Of(
                            row.AssetId is { } assetId ? assets.GetValueOrDefault(assetId) : null),
                        [OperationColumnId.Number] = OperationFigure.Of(workId is { } known ? numbers[known] : null),
                        [OperationColumnId.Conformity] = row.IsNonconforming is { } failed
                            ? OperationFigure.Of(
                                failed ? OperationTerm.InspectionNonconforming : OperationTerm.InspectionConforming)
                            : OperationFigure.Missing(OperationGap.NotKept),
                        [OperationColumnId.Score] = OperationFigure.Number(row.Score, OperationGap.NoSamples),
                    })
                    {
                        TimeZone = question.Sites[row.FacilityId].Zone.Id,
                        WorkOrderId = workId,
                        InspectionId = row.Id,
                    };
                }),
            ],
            new OperationLine(string.Empty, FiguresOf(results.Values)));
    }

    private async Task<List<Inspection>> ReadHandedInAsync(OperationQuestion question, CancellationToken cancellationToken)
    {
        var (sites, start, end) = (question.SiteIds, question.Start, question.End);
        var rows = await inspections.Visible(question.Grants, question.UserId).AsNoTracking()
            .Where(row => sites.Contains(row.FacilityId) && row.Status == InspectionStatus.HandedIn
                && row.HandedInAt >= start && row.HandedInAt < end)
            .OrderByDescending(row => row.HandedInAt).ThenBy(row => row.Id).Take(ReportLimits.MostRows + 1)
            .ToListAsync(cancellationToken);
        return rows.Whole().FindAll(row => question.Sites[row.FacilityId].Covers(row.HandedInAt!.Value));
    }

    private async Task<Dictionary<Guid, InspectionOutcome>> ReadResultsAsync(
        OperationQuestion question, List<Inspection> rows, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var found = (await findings.Visible(question.Grants, question.UserId)
            .Where(row => row.InspectionId != null && ids.Contains(row.InspectionId.Value))
            .Select(row => new
            {
                InspectionId = row.InspectionId!.Value,
                row.CreatedAt,
                PassedAt = context.FindingVerifications
                    .Where(check => check.FindingId == row.Id && check.Outcome == VerificationOutcome.Passed)
                    .Min(check => (DateTimeOffset?)check.DecidedAt),
            }).ToListAsync(cancellationToken)).ToLookup(row => row.InspectionId);
        var results = new Dictionary<Guid, InspectionOutcome>();
        foreach (var batch in rows.Chunk(FormBatch))
        {
            var read = await forms.ReadAsync(batch, cancellationToken);
            foreach (var row in batch)
            {
                var form = read[row.Id];
                var completion = InspectionSummary.Of(form).Completion;
                results[row.Id] = new InspectionOutcome(
                    row.WorkOrderId, completion.Answered, completion.Applicable, form.Result.CriticalFieldIds.Length,
                    found[row.Id].Count(),
                    [
                        .. found[row.Id].Where(finding => finding.PassedAt is not null)
                            .Select(finding => decimal.Floor(
                                (decimal)(finding.PassedAt!.Value - finding.CreatedAt).TotalMinutes)),
                    ],
                    form.Evidence.Count(piece =>
                        form.Find(piece.Row.FieldId) is SignatureField && form.IsSigned(piece, row)));
            }
        }

        return results;
    }

    private async Task<Dictionary<Guid, string>> ReadTitlesAsync(List<Inspection> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.ProcedureVersionId).Distinct().ToList();
        return await context.PublishedProcedures.Where(row => ids.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Title, cancellationToken);
    }

    /// <param name="Corrections">The minutes from each finding to its accepted correction.</param>
    private sealed record InspectionOutcome(
        Guid? WorkOrderId, int Answered, int Applicable, int CriticalFailures, int Findings,
        IReadOnlyList<decimal> Corrections, int Signatures);
}
