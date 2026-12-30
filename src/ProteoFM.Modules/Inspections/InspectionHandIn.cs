using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Compliance;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.EnvironmentDuties;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <summary>Takes a filled inspection. The server alone decides whether it is complete.</summary>
public sealed class InspectionHandIn(
    ProteoDbContext context, InspectionWriter writer, InspectionForms forms, InspectionReader reader,
    InspectionFindings findings, InspectionRoundClosing closing, EnvironmentRecorder duties, ComplianceRecorder records, EventRecorder events,
    TimeProvider clock)
{
    public Task<InspectionDetails> HandInAsync(
        ActiveSession active, Guid id, InspectionSubmission submission, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(submission);
        return writer.FillAsync(active, id, key, location, async (row, token) =>
        {
            if (row.Version != submission.Version)
            {
                throw InspectionRefusals.Outdated();
            }

            var form = await forms.ReadAsync(row, token);
            var unseen = await InspectionReviewService.FindOpenAsync(context, row, form, active.UserId, token);
            var faults = FaultsOf(form).Concat(unseen.Select(fieldId => (FieldId: fieldId, Fault: AnswerFault.NotReviewed)))
                .ToLookup(entry => entry.FieldId, entry => entry.Fault);
            if (faults.Count > 0)
            {
                throw InspectionRefusals.Incomplete(faults);
            }

            // What the scan refuses later would change a form that nobody can change any more.
            if (form.FieldsWithWaitingEvidence(row) is { Count: > 0 } waiting)
            {
                throw InspectionRefusals.EvidenceNotClean(waiting, AnswerFault.FileWaiting);
            }

            var result = form.Result;
            if (row.WorkOrderId is { } workId)
            {
                var work = await context.WorkOrders.SingleAsync(work => work.Id == workId, token);
                row.LocationId = work.LocationId;
                row.AssetId = work.AssetId;
            }

            row.Status = InspectionStatus.HandedIn;
            row.HandedInAt = clock.GetUtcNow();
            row.HandedInBy = active.UserId;
            row.Score = result.Score;
            row.IsNonconforming = result.IsNonconforming;
            row.Heading = await reader.ReadHeadingAsync(row, token);
            events.Audit("inspection.handed_in", Inspection.Subject, id, active.UserId);
            await findings.RecordAsync(row, form, submission.FollowUps ?? [], active.UserId, token);
            await duties.RecordAsync(row, form, active.UserId, token);
            if (row.RoundCheckpointId is { } checkpointId)
            {
                var round = await context.InspectionRounds.SingleAsync(
                    round => context.InspectionRoundCheckpoints.Any(
                        stop => stop.Id == checkpointId && stop.RoundId == round.Id), token);
                await closing.CloseWhenSettledAsync(round, active.UserId, row.HandedInAt.Value, token);
            }
        }, cancellationToken, (row, details, grants, token) =>
            records.RecordAsync(row, details, grants, active.UserId, token));
    }

    /// <summary>What still has to be answered, sent or signed.</summary>
    internal static IEnumerable<(Guid FieldId, AnswerFault Fault)> FaultsOf(InspectionForm form)
    {
        foreach (var state in form.Evaluation.FaultsUpToAndIncluding(ProcedurePhase.HandOver))
        {
            yield return (state.FieldId, state.Fault!.Value);
        }

        foreach (var fieldId in form.Result.FailedFieldIds)
        {
            if (form.Find(fieldId)!.NeedsPhotoOnFailure == true
                && !form.Evidence.Any(piece => piece.Row.FieldId == fieldId && piece.IsUsable
                    && FileKinds.IsImage(piece.File!.ContentType)))
            {
                yield return (fieldId, AnswerFault.PhotoMissing);
            }
        }
    }
}
