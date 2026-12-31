using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>
/// Joins a period with the form that records it. The value counts when the form is handed in: it is held against the limits
/// that are approved at that moment, and the result never changes.
/// </summary>
public sealed class EnvironmentRecorder(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EnvironmentReader reader,
    InspectionReader inspections, InspectionForms forms, EnvironmentCases cases, EventRecorder events, TimeProvider clock)
{
    /// <summary>Opens the form of a period, also when its time is over.</summary>
    /// <param name="firstDay">The first day of the period.</param>
    public Task<InspectionDetails> OpenAsync(
        ActiveSession active, Guid id, DateOnly firstDay, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockEnvironmentObligationAsync(id, token);
            var obligation = await reader.FindAsync(grants, active.UserId, id, token);
            if (!await reader.IsRecordedByAsync(obligation, grants, active.UserId, token))
            {
                throw EnvironmentRefusals.Forbidden();
            }

            var now = clock.GetUtcNow();
            var period = await FindOrAddAsync(obligation, firstDay, now, token);
            if (period.RecordedAt is not null)
            {
                throw EnvironmentRefusals.AlreadyRecorded();
            }

            if (await context.Inspections.AnyAsync(
                row => row.EnvironmentPeriodId == period.Id && row.Status == InspectionStatus.Open, token))
            {
                throw InspectionRefusals.AlreadyOpen();
            }

            var inspection = new Inspection
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = obligation.FacilityId,
                ProcedureVersionId = await FindFormAsync(obligation, token),
                EnvironmentPeriodId = period.Id,
                AssigneeId = await context.MembershipsOf(active.UserId).SingleAsync(token),
                DueAt = period.DueAt,
                StartedAt = now,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            context.Add(inspection);
            events.Audit(
                "inspection.created", Inspection.Subject, inspection.Id, active.UserId, new { obligationId = id });
            idempotency.Complete(key, $"{collection}/{inspection.Id}");
            await context.SaveOrRejectAsync("inspection.already_open", token);
            return await inspections.DescribeAsync(inspection, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Takes the value of a form that is handed in just now. The caller holds the obligation and has added the findings of
    /// the form, so a number that is outside twice still has one case.
    /// </summary>
    internal async Task RecordAsync(
        Inspection inspection, InspectionForm form, Guid userId, CancellationToken cancellationToken)
    {
        if (inspection.EnvironmentPeriodId is not { } periodId)
        {
            return;
        }

        var period = await context.EnvironmentPeriods.SingleAsync(row => row.Id == periodId, cancellationToken);
        var obligation = await context.EnvironmentObligations.SingleAsync(
            row => row.Id == period.ObligationId, cancellationToken);
        var fieldId = obligation.FieldId;
        var answer = form.IsVisible(fieldId)
            ? form.Given.OfType<NumberAnswer>().SingleOrDefault(given => given.FieldId == fieldId)
            : null;
        if (answer is null)
        {
            // Without the number the period would look recorded although nothing was measured.
            throw InspectionRefusals.Incomplete(
                new[] { AnswerFault.Missing }.ToLookup(_ => fieldId, fault => fault));
        }

        var limits = await context.EnvironmentThresholds.AsNoTracking()
            .Where(row => row.ObligationId == obligation.Id && row.State == EnvironmentThresholdState.Approved)
            .OrderByDescending(row => row.Number).FirstOrDefaultAsync(cancellationToken);
        period.Value = answer.Value;
        period.ThresholdId = limits?.Id;
        period.Outcome = limits is null ? EnvironmentOutcome.Unjudged
            : limits.Holds(answer.Value) ? EnvironmentOutcome.Within
            : EnvironmentOutcome.Outside;
        period.RecordedAt = inspection.HandedInAt;
        period.RecordedBy = userId;
        events.Audit(
            "environment_obligation.recorded", EnvironmentObligation.Subject, obligation.Id, userId,
            new { inspectionId = inspection.Id, outcome = period.Outcome.ToString() });

        // The worker may not have looked since the time was over. The late record does not hide that.
        if (period.RecordedAt >= period.DueAt && !await context.EnvironmentBreaches.AnyAsync(
            row => row.PeriodId == periodId && row.Kind == EnvironmentBreachKind.Late, cancellationToken))
        {
            await cases.OpenLateAsync(obligation, period, cancellationToken);
        }

        if (period.Outcome is EnvironmentOutcome.Outside)
        {
            var existing = context.Findings.Local.SingleOrDefault(
                row => row.InspectionId == inspection.Id && row.FieldId == fieldId);
            await cases.OpenOutsideAsync(obligation, period, inspection.Id, existing, userId, cancellationToken);
        }
    }

    private async Task<EnvironmentPeriod> FindOrAddAsync(
        EnvironmentObligation obligation, DateOnly firstDay, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await context.EnvironmentPeriods.SingleOrDefaultAsync(
            row => row.ObligationId == obligation.Id && row.FirstDay == firstDay, cancellationToken) is { } known)
        {
            return known;
        }

        var zone = await context.FindZoneAsync(obligation.FacilityId, cancellationToken);
        var span = obligation.SpansUntil(zone, now).SingleOrDefault(span => span.FirstDay == firstDay)
            ?? throw EnvironmentRefusals.NotFound();
        return context.AddPeriod(obligation, span);
    }

    /// <summary>The newest version of the form, as long as it still measures the same thing.</summary>
    private async Task<Guid> FindFormAsync(EnvironmentObligation obligation, CancellationToken cancellationToken)
    {
        await context.KeepProcedureAsync(obligation.ProcedureId, cancellationToken);
        var versionId = await context.NewestVersions([obligation.ProcedureId]).Select(form => form.Id)
            .SingleAsync(cancellationToken);
        var form = await forms.ReadProcedureAsync(versionId, cancellationToken);
        return EnvironmentReader.FindNumber(form.Definition, obligation.FieldId, obligation.Unit) is null
            ? throw EnvironmentRefusals.FormChanged()
            : versionId;
    }
}
