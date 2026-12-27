using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.FieldRules;

/// <summary>What somebody has to bring along to create work of a type.</summary>
public sealed record CreationCondition(
    Guid Id, FieldConditionKind Kind, string? Subject, PlaceTarget? Target, int? RadiusMeters);

/// <summary>One condition of a work order and how it stands for the person who does the work.</summary>
/// <param name="IsMet">The condition does not stop its stage any more.</param>
/// <param name="Refusal">The code with which the stage is refused. Null when the condition is met.</param>
/// <param name="Source">How sure the source of the live picture is. Null without one.</param>
/// <param name="Place">The last check of the place. Shown to the assigned person and to planners. Null without one.</param>
/// <param name="IsReleased">A planner gave an exception, so the condition counts as met without its proof.</param>
/// <param name="ReleaseReason">Shown to the assigned person and to planners.</param>
public sealed record FieldConditionItem(
    Guid Id, FieldStage Stage, FieldConditionKind Kind, string? Subject, PlaceTarget? Target, int? RadiusMeters,
    MeasuredQuantity? Quantity, MeasuredUnit? Unit, decimal? Least, decimal? Most, int? LeastCharacters, bool IsMet,
    string? Refusal, PictureSource? Source, PlaceState? Place,
    bool IsReleased, string? ReleaseReason);

/// <summary>The last check of a place. The numbers go away after the days that the rule names.</summary>
/// <param name="IsAccepted">What a planner decided about an uncertain result. Null without a decision.</param>
public sealed record PlaceState(
    Guid Id, PlaceOutcome Outcome, DateTimeOffset CheckedAt, bool? IsAccepted, double? DistanceMeters,
    double? AccuracyMeters, DateTimeOffset? MeasuredAt);

/// <summary>The decision about an uncertain place.</summary>
/// <param name="Version">The version of the work that the decision is based on.</param>
/// <param name="CheckId">The check that the planner has seen.</param>
public sealed record PlaceReview(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid CheckId, [property: JsonRequired] bool Accept,
    string Reason);

/// <param name="Version">The version of the work that the decision is based on.</param>
public sealed record ConditionRelease([property: JsonRequired] int Version, string Reason);

/// <summary>What the person records for a condition. Which fields are needed depends on its kind.</summary>
/// <param name="FileId">A picture that the person added to the work: for a signature or a live picture.</param>
/// <param name="Value">What the instrument showed, with at most six decimals: for a measurement.</param>
/// <param name="Unit">The unit that the person read and confirms: for a measurement.</param>
/// <param name="Origin">What the client did to get the picture: for a live picture.</param>
public sealed record NewFieldProof(
    Guid? FileId = null, decimal? Value = null, MeasuredUnit? Unit = null, PictureOrigin? Origin = null);

/// <summary>Shows the conditions of work and records what meets them.</summary>
public sealed class FieldConditionService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    WorkOrderReader reader, WorkOrderService workOrders, FieldRuleGate gate, PlaceChecker places, MeasurementFindings findings,
    TimeProvider clock)
{
    private const decimal LargestValue = 999_999_999_999m;

    /// <summary>What the newest rules ask for before work of the type exists. Without a type: a service request.</summary>
    public Task<IReadOnlyList<CreationCondition>> ReadCreationAsync(
        ActiveSession active, Guid? workTypeId, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync<IReadOnlyList<CreationCondition>>(active, async (_, token) =>
        {
            var typeId = await context.WorkTypes
                .Where(row => workTypeId == null ? row.Key == WorkType.ServiceRequest : row.Id == workTypeId)
                .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(token) ?? throw FieldRuleRefusals.NotFound();
            if (await context.NewestFieldRulesAsync(typeId, token) is not { } versionId)
            {
                return [];
            }

            return
            [
                .. from condition in await gate.ConditionsAsync(versionId, FieldStage.Create, token)
                   select new CreationCondition(
                       condition.Id, condition.Kind, condition.Subject, condition.Target, condition.RadiusMeters),
            ];
        }, cancellationToken);

    /// <summary>How the conditions stand for the assigned person. Whoever sees the work sees them.</summary>
    public Task<IReadOnlyList<FieldConditionItem>> ListAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
            await DescribeAsync(await reader.FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);
    }

    /// <summary>Records a declaration, a signature or a measurement for one condition.</summary>
    public Task<IReadOnlyList<FieldConditionItem>> RecordAsync(
        ActiveSession active, Guid id, Guid conditionId, NewFieldProof proof, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(proof);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var (work, condition) = await FindOwnAsync(active, grants, id, conditionId, token);
            await RequireFittingAsync(work, condition, proof, active.UserId, token);
            var isMeasured = condition.Kind == FieldConditionKind.FinalMeasurement;
            var row = new FieldProof
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                WorkOrderId = work.Id,
                FieldRuleVersionId = work.FieldRuleVersionId!.Value,
                ConditionId = condition.Id,
                Kind = condition.Kind,
                RecordedBy = active.UserId,
                RecordedAt = clock.GetUtcNow(),
                FileId = proof.FileId,
                Value = isMeasured ? proof.Value : null,
                Unit = isMeasured ? proof.Unit : null,
                Source = condition.Kind == FieldConditionKind.LivePicture ? PictureSource.NotProven : null,
            };
            context.Add(row);
            events.Audit(
                "work_order.condition_recorded", WorkOrder.Subject, id, active.UserId,
                new { conditionId, condition.Kind });
            if (row.Value is { } value)
            {
                await FollowUpAsync(work, condition, row, MeasuredUnits.IsExceeded(condition, value), token);
            }

            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await DescribeAsync(work, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Compares the position of the person with the center. The result is recorded also when it is outside: the start or the
    /// hand-in is refused then.
    /// </summary>
    public Task<IReadOnlyList<FieldConditionItem>> CheckPlaceAsync(
        ActiveSession active, Guid id, Guid conditionId, Position position, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(position);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var (work, condition) = await FindOwnAsync(active, grants, id, conditionId, token);
            if (condition.Kind != FieldConditionKind.Place)
            {
                throw FieldRuleRefusals.NotFound();
            }

            var check = await places.CheckAsync(
                new(work.Id, work.TenantId, work.FacilityId, work.AssetId, work.FieldRuleVersionId!.Value, active.UserId),
                condition, position, token);
            events.Audit(
                "work_order.place_checked", WorkOrder.Subject, id, active.UserId, new { conditionId, check.Outcome });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await DescribeAsync(work, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>A planner of the facility decides about an uncertain place. Nobody decides about their own.</summary>
    public Task<WorkOrderDetails> ReviewPlaceAsync(
        ActiveSession active, Guid id, Guid conditionId, PlaceReview review, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(review);
        return workOrders.ChangeAsync(
            active, id, review.Version, WorkOrderAction.Edit, key, location, async (work, token) =>
            {
                RequireReason(review.Reason);
                var check = await context.PlaceChecks.SingleOrDefaultAsync(
                    row => row.Id == review.CheckId && row.WorkOrderId == id && row.ConditionId == conditionId
                        && row.FieldRuleVersionId == work.FieldRuleVersionId && row.Outcome == PlaceOutcome.Uncertain,
                    token) ?? throw FieldRuleRefusals.NotFound();
                if (check.CheckedBy == active.UserId)
                {
                    throw FieldRuleRefusals.OwnException();
                }

                if (check.ReviewedBy is not null)
                {
                    throw FieldRuleRefusals.Changed();
                }

                check.ReviewedBy = active.UserId;
                check.ReviewedAt = clock.GetUtcNow();
                check.IsAccepted = review.Accept;
                check.ReviewReason = review.Reason.Trim();
                events.Audit(
                    "work_order.place_reviewed", WorkOrder.Subject, id, active.UserId,
                    new { conditionId, checkId = check.Id, review.Accept });
            }, cancellationToken);
    }

    /// <summary>
    /// A planner of the facility lets one condition of this work go, with a reason. Nobody does it for work of their own.
    /// </summary>
    public Task<WorkOrderDetails> ReleaseAsync(
        ActiveSession active, Guid id, Guid conditionId, ConditionRelease release, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(release);
        return workOrders.ChangeAsync(
            active, id, release.Version, WorkOrderAction.Edit, key, location, async (work, token) =>
            {
                RequireReason(release.Reason);
                var conditions = await gate.ConditionsOfAsync(work, token);
                if (!conditions.Any(one => one.Id == conditionId && one.Stage != FieldStage.Create))
                {
                    throw FieldRuleRefusals.NotFound();
                }

                if (await gate.IsAssigneeAsync(work, active.UserId, token))
                {
                    throw FieldRuleRefusals.OwnException();
                }

                if (await context.FieldRuleReleases.AnyAsync(
                    row => row.WorkOrderId == id && row.FieldRuleVersionId == work.FieldRuleVersionId
                        && row.ConditionId == conditionId && row.GrantedBy == active.UserId, token))
                {
                    throw FieldRuleRefusals.Changed();
                }

                context.Add(new FieldRuleRelease
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = work.TenantId,
                    WorkOrderId = id,
                    FieldRuleVersionId = work.FieldRuleVersionId!.Value,
                    ConditionId = conditionId,
                    Reason = release.Reason.Trim(),
                    GrantedBy = active.UserId,
                    GrantedAt = clock.GetUtcNow(),
                });
                events.Audit(
                    "work_order.condition_released", WorkOrder.Subject, id, active.UserId, new { conditionId });
            }, cancellationToken);
    }

    /// <summary>
    /// The one place that answers an exceeded limit: it opens the finding in this transaction. The lock of the work order
    /// keeps the second measurement from a second one. A later value inside the limits is only noted at the finding.
    /// </summary>
    private async Task FollowUpAsync(
        WorkOrder work, FieldCondition condition, FieldProof proof, bool isExceeded, CancellationToken cancellationToken)
    {
        var known = await context.ThresholdFollowUps.AsNoTracking().SingleOrDefaultAsync(
            row => row.WorkOrderId == work.Id && row.ConditionId == condition.Id, cancellationToken);
        if (known is not null)
        {
            if (!isExceeded && known.FindingId is { } findingId)
            {
                findings.NoteInside(findingId, proof.RecordedBy);
            }

            return;
        }

        if (!isExceeded)
        {
            return;
        }

        var finding = await findings.RecordAsync(work, condition, proof, cancellationToken);
        context.Add(new ThresholdFollowUp
        {
            Id = Guid.CreateVersion7(),
            TenantId = proof.TenantId,
            WorkOrderId = proof.WorkOrderId,
            ConditionId = proof.ConditionId,
            ProofId = proof.Id,
            FindingId = finding.Id,
            FacilityId = finding.FacilityId,
            CreatedAt = proof.RecordedAt,
        });
        events.Audit(
            "work_order.threshold_exceeded", WorkOrder.Subject, proof.WorkOrderId, proof.RecordedBy,
            new { proof.ConditionId });
    }

    private static void RequireReason(string? reason)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>
    /// The work, held until the end, and one of its conditions. Only the assigned person records something, and only while
    /// the stage of the condition is ahead. The place of the start also stays open for a visit that waits for its arrival.
    /// </summary>
    private async Task<(WorkOrder Work, FieldCondition Condition)> FindOwnAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, Guid conditionId,
        CancellationToken cancellationToken)
    {
        await context.LockWorkOrderAsync(id, cancellationToken);
        var work = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        if (!await reader.IsWorkerAsync(work, grants, active.UserId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }

        var conditions = await gate.ConditionsOfAsync(work, cancellationToken);
        var condition = conditions.SingleOrDefault(one => one.Id == conditionId && one.Stage != FieldStage.Create)
            ?? throw FieldRuleRefusals.NotFound();
        var action = condition.Stage == FieldStage.Start ? WorkOrderAction.Start : WorkOrderAction.Submit;
        var isOpen = WorkOrderRules.Allows(work.Status, action)
            || (condition is { Stage: FieldStage.Start, Kind: FieldConditionKind.Place } && FieldRuleGate.IsBegun(work)
                && await WaitsForArrivalAsync(id, cancellationToken));
        return isOpen ? (work, condition) : throw WorkOrderRefusals.WrongStatus();
    }

    /// <summary>Begun work can get another person or a new round. The next arrival needs a proof then.</summary>
    private Task<bool> WaitsForArrivalAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        context.Visits.AnyAsync(
            visit => visit.ArrivedAt == null && context.Bookings.Any(
                booking => booking.Id == visit.BookingId && booking.WorkOrderId == workOrderId && booking.ReleasedAt == null),
            cancellationToken);

    private async Task RequireFittingAsync(
        WorkOrder work, FieldCondition condition, NewFieldProof proof, Guid userId, CancellationToken cancellationToken)
    {
        RejectedException.ThrowIfAny(ErrorsOf(condition.Kind, proof));
        if (condition.Kind == FieldConditionKind.LivePicture && proof.Origin != PictureOrigin.Camera)
        {
            throw FieldRuleRefusals.NoLivePicture();
        }

        if (condition.Kind == FieldConditionKind.FinalMeasurement && proof.Unit != condition.Unit)
        {
            throw FieldRuleRefusals.UnitNotConfirmed();
        }

        if (proof.FileId is { } fileId && !await gate.UsableFilesOf(work, userId).AnyAsync(
            file => file.Id == fileId && FileKinds.Images.Contains(file.ContentType), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("fileId");
        }

        // A picture of a signature is no picture of the place, and the other way around.
        if (await context.FieldProofs.AnyAsync(
            row => row.WorkOrderId == work.Id && row.FileId != null && row.FileId == proof.FileId
                && row.Kind != condition.Kind, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("fileId");
        }
    }

    private static Dictionary<string, string[]> ErrorsOf(FieldConditionKind kind, NewFieldProof proof)
    {
        var (needsFile, needsValue) = kind switch
        {
            FieldConditionKind.DocumentRead or FieldConditionKind.VideoWatched => (false, false),
            FieldConditionKind.ReporterSignature => (true, false),
            FieldConditionKind.LivePicture => (proof.Origin != PictureOrigin.PermissionRefused, false),
            FieldConditionKind.FinalMeasurement => (false, true),
            _ => throw FieldRuleRefusals.NotFound(),
        };
        var errors = new Dictionary<string, string[]>();
        errors.CheckGiven("fileId", needsFile, proof.FileId is not null);
        errors.CheckGiven("origin", kind == FieldConditionKind.LivePicture, proof.Origin is not null);
        errors.CheckGiven("value", needsValue, proof.Value is not null);
        errors.CheckGiven("unit", needsValue, proof.Unit is not null);
        if (proof.Value is { } value
            && (Math.Abs(value) > LargestValue || decimal.Round(value, FieldProof.Scale) != value))
        {
            errors["value"] = ["not_supported"];
        }

        return errors;
    }

    private async Task<IReadOnlyList<FieldConditionItem>> DescribeAsync(
        WorkOrder work, IReadOnlyCollection<AccessGrant> grants, Guid readerId, CancellationToken cancellationToken)
    {
        var conditions = await gate.ConditionsOfAsync(work, cancellationToken);
        if (conditions.Count == 0)
        {
            return [];
        }

        var assigneeId = await context.Memberships.Where(row => row.Id == work.AssigneeId)
            .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(cancellationToken);
        var showsDetails = assigneeId == readerId
            || AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId);
        var facts = await gate.FactsAsync(
            work, assigneeId ?? readerId, work.Solution, cancellationToken, isOnlyShown: assigneeId is null);
        return
        [
            .. from condition in conditions
               where condition.Stage != FieldStage.Create
               let refusal = showsDetails ? facts.RefusalOf(condition) : facts.NeutralRefusalOf(condition)
               let release = facts.ReleaseOf(condition)
               select new FieldConditionItem(
                   condition.Id, condition.Stage, condition.Kind, condition.Subject, condition.Target,
                   condition.RadiusMeters, condition.Quantity, condition.Unit, condition.Least, condition.Most,
                   condition.LeastCharacters, refusal is null, refusal,
                   facts.Proofs.FirstOrDefault(proof => proof.ConditionId == condition.Id)?.Source,
                   showsDetails ? StateOf(facts.LastPlaceOf(condition)) : null, release is not null,
                   showsDetails ? release?.Reason : null),
        ];
    }

    private static PlaceState? StateOf(PlaceCheck? check) => check is null
        ? null
        : new PlaceState(
            check.Id, check.Outcome, check.CheckedAt, check.IsAccepted, check.DistanceMeters, check.AccuracyMeters,
            check.MeasuredAt);
}
