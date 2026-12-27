using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Findings;

/// <summary>Writes findings down, names who corrects them, and takes the corrections.</summary>
public sealed class FindingService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    FindingReader reader, FindingWriter writer, WorkOrderReader workOrders, CorrectiveWork correctiveWork,
    FindingNotifier notifier, LastControls lastControls, TimeProvider clock)
{
    private static readonly List<Role> Viewers = AccessRules.RolesWith(Permission.ViewWorkOrders);

    public Task<FindingDetails> CreateAsync(
        ActiveSession active, NewFinding request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", request.Title, ProcedureLimits.LongestLabel);
        errors.CheckOptionalText("description", request.Description, Lengths.Description);
        CheckValue(errors, request.Severity);
        if (new[] { request.WorkOrderId, request.AssetId, request.LocationId }.Count(target => target is not null) != 1)
        {
            errors["locationId"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var target = await FindTargetAsync(request, grants, active.UserId, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, target.FacilityId)
                && !AssignmentRules.IsTechnician(grants, target.FacilityId))
            {
                throw FindingRefusals.Forbidden();
            }

            var created = new Finding
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = target.FacilityId,
                WorkOrderId = request.WorkOrderId,
                AssetId = target.AssetId,
                LocationId = target.LocationId,
                Title = request.Title.Trim(),
                Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
                Severity = request.Severity,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(created);
            events.Audit("finding.created", Finding.Subject, created.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{created.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(created, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Names the person, the due time and the severity. It can be repeated until the correction is handed over.</summary>
    public Task<FindingDetails> AssignAsync(
        ActiveSession active, Guid id, FindingAssignment assignment, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(assignment);
        var dueAt = WholeMicroseconds(assignment.DueAt.ToUniversalTime());
        var errors = new Dictionary<string, string[]>();
        CheckValue(errors, assignment.Severity);
        RejectedException.ThrowIfAny(errors);
        return writer.ChangeAsync(active, id, assignment.Version, key, location, async (row, grants, token) =>
        {
            RequirePlanner(row, grants);
            RequireOwed(row);
            if (row.IsCriticalQuestion && assignment.Severity != FindingSeverity.Critical)
            {
                throw FindingRefusals.CriticalQuestion();
            }

            // A late finding keeps its date while only the person or the severity changes.
            if (row.DueAt != dueAt && dueAt <= clock.GetUtcNow())
            {
                throw FieldChecks.NotSupported("dueAt");
            }

            if (!await context.Memberships.AnyAsync(
                member => member.Id == assignment.ResponsibleId && member.IsActive && context.RoleAssignments.Any(grant =>
                    grant.MembershipId == member.Id && Viewers.Contains(grant.Role)
                    && (grant.FacilityId == null || grant.FacilityId == row.FacilityId)),
                token))
            {
                throw FindingRefusals.WrongTarget("responsibleId");
            }

            events.Audit(
                "finding.assigned", Finding.Subject, id, active.UserId,
                new AssignmentRecord(row.ResponsibleId, assignment.ResponsibleId));
            var isNews = row.ResponsibleId != assignment.ResponsibleId || row.DueAt != dueAt;
            row.Severity = assignment.Severity;
            row.ResponsibleId = assignment.ResponsibleId;
            row.State = FindingState.InCorrection;
            if (row.DueAt != dueAt)
            {
                row.DueAt = dueAt;
                FindingSchedule.Restart(row, clock.GetUtcNow(), await LevelsOfAsync(row.FacilityId, token));
            }

            FindingSchedule.Follow(row);
            if (isNews)
            {
                await notifier.TellResponsibleAsync(row, NotificationKind.FindingAssigned, active.UserId, token);
            }
        }, cancellationToken);
    }

    /// <summary>Hands the correction over to a second person. The responsible person or a planner does this.</summary>
    public Task<FindingDetails> CorrectAsync(
        ActiveSession active, Guid id, NewCorrection correction, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(correction);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("rootCause", correction.RootCause, Lengths.Description);
        errors.CheckText("correction", correction.Correction, Lengths.Description);
        errors.CheckOptionalText("prevention", correction.Prevention, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        return writer.ChangeAsync(active, id, correction.Version, key, location, async (row, grants, token) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId)
                && !await reader.IsResponsibleAsync(row, active.UserId, token))
            {
                throw FindingRefusals.Forbidden();
            }

            RequireOwed(row);
            if (string.IsNullOrWhiteSpace(correction.Prevention) && await lastControls.NeedsPreventionAsync(row, token))
            {
                throw ControlRefusals.PreventionRequired();
            }

            await RequireOrderDoneAsync(context, row, token);
            var now = clock.GetUtcNow();
            context.Add(new FindingCorrection
            {
                Id = Guid.CreateVersion7(),
                TenantId = row.TenantId,
                FindingId = row.Id,
                RootCause = correction.RootCause.Trim(),
                Correction = correction.Correction.Trim(),
                Prevention = string.IsNullOrWhiteSpace(correction.Prevention) ? null : correction.Prevention.Trim(),
                CorrectedBy = active.UserId,
                CorrectedAt = now,
            });
            row.CorrectedAt = now;
            row.State = FindingState.AwaitingVerification;
            FindingSchedule.Follow(row);
            events.Audit("finding.corrected", Finding.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Gives the one corrective work of the finding, whoever asks and however often.</summary>
    public Task<FindingDetails> CreateOrderAsync(
        ActiveSession active, Guid id, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return writer.ChangeAsync(active, id, version: null, key, location, async (row, grants, token) =>
        {
            RequirePlanner(row, grants);
            await correctiveWork.RequireAsync(row, active.UserId, token);
        }, cancellationToken, token => context.HoldCleaningProgramAsync(id, token));
    }

    internal static void RequirePlanner(Finding row, IReadOnlyCollection<Grant> grants)
    {
        if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId))
        {
            throw FindingRefusals.Forbidden();
        }
    }

    internal static void RequireOwed(Finding row)
    {
        if (!FindingRules.Owed.Contains(row.State))
        {
            throw FindingRefusals.WrongState();
        }
    }

    private static void CheckValue(Dictionary<string, string[]> errors, FindingSeverity severity)
    {
        if (!Enum.IsDefined(severity))
        {
            errors["severity"] = ["not_supported"];
        }
    }

    /// <summary>What the database keeps of a time. Without this, the same due time would look like a new one.</summary>
    private static DateTimeOffset WholeMicroseconds(DateTimeOffset time) =>
        time.AddTicks(-(time.Ticks % TimeSpan.TicksPerMicrosecond));

    /// <summary>The rules of the facility, or else those of the organization.</summary>
    private async Task<List<EscalationLevel>> LevelsOfAsync(Guid facilityId, CancellationToken cancellationToken) =>
        await context.EscalationRuleSets.AsNoTracking()
            .Where(rules => rules.FacilityId == facilityId || rules.FacilityId == null)
            .OrderBy(rules => rules.FacilityId == null).Select(rules => rules.Levels)
            .FirstOrDefaultAsync(cancellationToken) ?? [];

    /// <summary>Refuses while somebody still has to do the corrective work.</summary>
    internal static async Task RequireOrderDoneAsync(
        ProteoDbContext context, Finding row, CancellationToken cancellationToken)
    {
        if (row.CorrectiveWorkOrderId is { } workId)
        {
            var status = await context.WorkOrders.Where(work => work.Id == workId).Select(work => work.Status)
                .SingleAsync(cancellationToken);
            if (status != WorkOrderStatus.PendingReview && !WorkOrderRules.IsFinished(status))
            {
                throw FindingRefusals.OrderOpen();
            }
        }
    }

    /// <summary>The finding keeps the place and the asset of this moment, also when they change later.</summary>
    private async Task<Target> FindTargetAsync(
        NewFinding request, IReadOnlyCollection<Grant> grants, Guid userId, CancellationToken cancellationToken)
    {
        if (request.WorkOrderId is { } workId)
        {
            var work = await workOrders.FindAsync(grants, userId, workId, cancellationToken);
            return new Target(work.FacilityId, work.LocationId, work.AssetId);
        }

        if (request.AssetId is { } assetId)
        {
            return await context.Assets.Where(asset => asset.Id == assetId && asset.IsActive)
                .Select(asset => new Target(asset.FacilityId, asset.LocationId, asset.Id))
                .SingleOrDefaultAsync(cancellationToken) ?? throw FindingRefusals.WrongTarget("assetId");
        }

        var place = await context.LocationNodes.SingleOrDefaultAsync(
            row => row.Id == request.LocationId && row.IsActive, cancellationToken)
            ?? throw FindingRefusals.WrongTarget("locationId");
        return new Target(place.FacilityId, place.Kind == LocationKind.Facility ? null : place.Id, null);
    }

    private sealed record Target(Guid FacilityId, Guid? LocationId, Guid? AssetId);
}
