using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Cleaning;

/// <summary>Makes one work out of everything that is reported about a place, however often and in whichever round.</summary>
public sealed class CleaningFollowUps(ProteoDbContext context, CorrectiveWork correctiveWork, EventRecorder events)
{
    /// <summary>
    /// Takes the findings of one hand-in. The program is held until the end of the transaction, so two reports at the same
    /// moment come one after the other. The unique index of the table keeps a second open row out in any case.
    /// </summary>
    /// <param name="handedInAt">
    /// The time that the inspection keeps. An ended follow-up closes at exactly this time, because the round tells by it
    /// which work belongs to its own report.
    /// </param>
    internal async Task ReportAsync(
        Guid programId, IReadOnlyList<Finding> findings, Guid userId, DateTimeOffset handedInAt,
        CancellationToken cancellationToken)
    {
        // The gravest one gives the work its name and its priority.
        if (findings.OrderByDescending(finding => finding.IsCriticalQuestion).FirstOrDefault() is not
            { LocationId: { } locationId } first)
        {
            return;
        }

        await context.LockProgramAsync(programId, cancellationToken);
        var present = await context.CleaningFollowUps.SingleOrDefaultAsync(
            row => row.ProgramId == programId && row.LocationId == locationId && row.ClosedAt == null, cancellationToken);

        // Stored now, also when no work can be made, because the earlier findings may close before somebody makes it.
        var originId = await context.FindOriginAsync(programId, locationId, cancellationToken);
        foreach (var finding in findings)
        {
            finding.OriginWorkOrderId = originId;
        }

        // Never before the last report, so that the times of a row stay in order.
        var now = handedInAt;
        if (present is not null)
        {
            now = now > present.ReportedAt ? now : present.ReportedAt;
            if (await context.IsWorkOpenAsync(present.WorkOrderId, cancellationToken))
            {
                present.Reports++;
                present.ReportedAt = now;
                events.Audit("cleaning.reported_again", CleaningFollowUp.Subject, present.Id, userId, new { findingId = first.Id });
                return;
            }

            // The index looks at each statement, so the old row ends before the new one comes.
            await context.CleaningFollowUps.Where(row => row.Id == present.Id)
                .ExecuteUpdateAsync(row => row.SetProperty(entry => entry.ClosedAt, now), cancellationToken);
        }

        var authorId = await context.InspectionPrograms.Where(row => row.Id == programId).Select(row => row.CreatedBy)
            .SingleAsync(cancellationToken);
        if (!await correctiveWork.TryMakeAsync(first, authorId, cancellationToken))
        {
            return;
        }

        // One work belongs to one finding. The others of this report are covered by it.
        foreach (var other in findings.Where(finding => finding != first))
        {
            other.OriginWorkOrderId = first.CorrectiveWorkOrderId;
        }

        var row = new CleaningFollowUp
        {
            Id = Guid.CreateVersion7(),
            TenantId = first.TenantId,
            FacilityId = first.FacilityId,
            ProgramId = programId,
            LocationId = locationId,
            WorkOrderId = first.CorrectiveWorkOrderId!.Value,
            Reports = 1,
            OpenedAt = now,
            ReportedAt = now,
        };
        context.Add(row);
        events.Audit("cleaning.follow_up_created", CleaningFollowUp.Subject, row.Id, userId, new { findingId = first.Id });
    }
}
