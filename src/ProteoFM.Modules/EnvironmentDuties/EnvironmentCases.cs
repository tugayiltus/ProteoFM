using System.Globalization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>
/// Opens the one case of a breach: a finding, with the rules for its correction and its verification that every finding
/// has. The caller holds the obligation, and a unique index stands behind that.
/// </summary>
public sealed class EnvironmentCases(
    ProteoDbContext context, CorrectiveWork correctiveWork, Notifier notifier, EventRecorder events, TimeProvider clock)
{
    private const string DayFormat = "yyyy-MM-dd";

    /// <summary>No record was there when its time was over.</summary>
    internal Task OpenLateAsync(
        EnvironmentObligation obligation, EnvironmentPeriod period, CancellationToken cancellationToken) =>
        OpenAsync(
            obligation, EnvironmentBreachKind.Late, period.Id, documentId: null,
            $"{obligation.Name} {Write(period.FirstDay)} / {Write(period.LastDay)}", cancellationToken);

    /// <summary>The document ended without a renewal.</summary>
    internal Task OpenLapsedAsync(
        EnvironmentObligation obligation, EnvironmentDocument document, CancellationToken cancellationToken) =>
        OpenAsync(
            obligation, EnvironmentBreachKind.RenewalLapsed, periodId: null, document.Id,
            $"{document.Name} {Write(document.ValidUntil!.Value)}", cancellationToken);

    /// <summary>The value is outside the limits. When the form made a finding of the same number, that one is the case.</summary>
    /// <param name="existing">The finding of the number, or nothing.</param>
    internal async Task OpenOutsideAsync(
        EnvironmentObligation obligation, EnvironmentPeriod period, Guid inspectionId, Finding? existing, Guid userId,
        CancellationToken cancellationToken)
    {
        var finding = existing;
        if (finding is null)
        {
            var value = period.Value!.Value.ToString(CultureInfo.InvariantCulture);
            finding = New(obligation, $"{obligation.Name}: {value} {obligation.Unit}", userId, inspectionId);
            await AddAsync(finding, userId, cancellationToken);
        }

        await JoinAsync(obligation, EnvironmentBreachKind.Threshold, period.Id, null, finding.Id, userId, cancellationToken);
    }

    private async Task OpenAsync(
        EnvironmentObligation obligation, EnvironmentBreachKind kind, Guid? periodId, Guid? documentId, string title,
        CancellationToken cancellationToken)
    {
        // Time opened it. The finding still needs a person, and that is whoever set the obligation up.
        var finding = New(obligation, title, obligation.CreatedBy, inspectionId: null);
        await AddAsync(finding, userId: null, cancellationToken);
        await JoinAsync(obligation, kind, periodId, documentId, finding.Id, actorUserId: null, cancellationToken);
    }

    private Finding New(EnvironmentObligation obligation, string title, Guid userId, Guid? inspectionId) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = obligation.TenantId,
        FacilityId = obligation.FacilityId,
        InspectionId = inspectionId,
        FieldId = inspectionId is null ? null : obligation.FieldId,
        Title = title.Length <= ProcedureLimits.LongestLabel ? title : title[..ProcedureLimits.LongestLabel],
        Severity = FindingSeverity.Medium,
        CreatedBy = userId,
        CreatedAt = clock.GetUtcNow(),
    };

    private async Task AddAsync(Finding finding, Guid? userId, CancellationToken cancellationToken)
    {
        context.Add(finding);
        events.Audit("finding.created", Finding.Subject, finding.Id, userId);
        await correctiveWork.FollowRuleAsync(finding, cancellationToken);
    }

    private async Task JoinAsync(
        EnvironmentObligation obligation, EnvironmentBreachKind kind, Guid? periodId, Guid? documentId, Guid findingId,
        Guid? actorUserId, CancellationToken cancellationToken)
    {
        var breach = new EnvironmentBreach
        {
            Id = Guid.CreateVersion7(),
            TenantId = obligation.TenantId,
            FacilityId = obligation.FacilityId,
            ObligationId = obligation.Id,
            PeriodId = periodId,
            DocumentId = documentId,
            Kind = kind,
            FindingId = findingId,
            CreatedAt = clock.GetUtcNow(),
        };
        context.Add(breach);
        events.Audit(
            "environment_obligation.breached", EnvironmentObligation.Subject, obligation.Id, actorUserId,
            new { kind = kind.ToString(), findingId });
        var users = await notifier.PlannersOfAsync(obligation.FacilityId, default, cancellationToken);
        notifier.NotifyAboutEnvironment(
            obligation.Id, $"environment_breach:{breach.Id}", actorUserId,
            users.Select(user => new NotificationTarget(user, NotificationKind.EnvironmentBreached)));
    }

    private static string Write(DateOnly day) => day.ToString(DayFormat, CultureInfo.InvariantCulture);
}
