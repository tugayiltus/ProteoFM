using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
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
public sealed record FieldConditionItem(
    Guid Id, FieldStage Stage, FieldConditionKind Kind, string? Subject, PlaceTarget? Target, int? RadiusMeters,
    MeasuredQuantity? Quantity, MeasuredUnit? Unit, decimal? Least, decimal? Most, int? LeastCharacters, bool IsMet,
    string? Refusal, PictureSource? Source);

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
    WorkOrderReader reader, FieldRuleGate gate, TimeProvider clock)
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
            await DescribeAsync(await reader.FindAsync(grants, active.UserId, id, token), active.UserId, token),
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
            context.Add(new FieldProof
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
            });
            events.Audit(
                "work_order.condition_recorded", WorkOrder.Subject, id, active.UserId,
                new { conditionId, condition.Kind });
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await DescribeAsync(work, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>
    /// The work, held until the end, and one of its conditions. Only the assigned person records something, and only while
    /// the stage of the condition is ahead.
    /// </summary>
    private async Task<(WorkOrder Work, FieldCondition Condition)> FindOwnAsync(
        ActiveSession active, IReadOnlyCollection<Grant> grants, Guid id, Guid conditionId,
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
        return WorkOrderRules.Allows(work.Status, action) ? (work, condition) : throw WorkOrderRefusals.WrongStatus();
    }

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
        WorkOrder work, Guid readerId, CancellationToken cancellationToken)
    {
        var conditions = await gate.ConditionsOfAsync(work, cancellationToken);
        if (conditions.Count == 0)
        {
            return [];
        }

        var workerId = await context.Memberships.Where(row => row.Id == work.AssigneeId)
            .Select(row => (Guid?)row.UserId).SingleOrDefaultAsync(cancellationToken) ?? readerId;
        var facts = await gate.FactsAsync(work, workerId, work.Solution, cancellationToken);
        return
        [
            .. from condition in conditions
               where condition.Stage != FieldStage.Create
               let refusal = facts.RefusalOf(condition)
               select new FieldConditionItem(
                   condition.Id, condition.Stage, condition.Kind, condition.Subject, condition.Target,
                   condition.RadiusMeters, condition.Quantity, condition.Unit, condition.Least, condition.Most,
                   condition.LeastCharacters, refusal is null, refusal,
                   facts.Proofs.FirstOrDefault(proof => proof.ConditionId == condition.Id)?.Source),
        ];
    }
}
