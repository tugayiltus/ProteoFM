using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Starts rounds by hand and leads through their checkpoints.</summary>
public sealed class InspectionRoundService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    InspectionProgramReader programs, InspectionRoundReader reader, InspectionRoundMaker maker,
    InspectionRoundClosing closing, InspectionService inspections, InspectionReader inspectionReader, PlaceRules places,
    CleaningGate cleaning, PatrolGate patrols, TimeProvider clock)
{
    /// <summary>Also for an inactive program, so that a person can go round when it is needed.</summary>
    public Task<InspectionRoundDetails> StartAsync(
        ActiveSession active, Guid programId, WriteKey? key, string collection, CancellationToken cancellationToken) =>
        StartAsync(active, programId, key, collection, static (_, details, _) => Task.FromResult(details), cancellationToken);

    /// <param name="describe">Makes the answer inside the same transaction.</param>
    internal Task<TDetails> StartAsync<TDetails>(
        ActiveSession active, Guid programId, WriteKey? key, string collection,
        Func<IReadOnlyCollection<AccessGrant>, InspectionRoundDetails, CancellationToken, Task<TDetails>> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockProgramAsync(programId, token);

            // Whoever sees a program without planning for it is responsible for one of its checkpoints.
            var program = await programs.FindAsync(grants, active.UserId, programId, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, program.FacilityId)
                && !AssignmentRules.IsTechnician(grants, program.FacilityId))
            {
                throw InspectionRefusals.Forbidden();
            }

            await places.FindAsync(program.FacilityId, null, null, token);
            var round = await maker.StartAsync(program, active.UserId, clock.GetUtcNow(), token);
            idempotency.Complete(key, $"{collection}/{round.Id}");
            await context.SaveChangesAsync(token);
            return await describe(grants, await reader.DescribeAsync(round, grants, active.UserId, token), token);
        }, cancellationToken);
    }

    /// <summary>Opens the inspection of the next checkpoint, with the version of the round. The first one begins the round.</summary>
    public Task<InspectionDetails> OpenAsync(
        ActiveSession active, Guid id, Guid checkpointId, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        OpenAsync(active, id, checkpointId, code: null, key, collection, cancellationToken);

    /// <param name="code">What stands on the label at the place. Only rounds of cleaning and patrols ask for it.</param>
    internal Task<InspectionDetails> OpenAsync(
        ActiveSession active, Guid id, Guid checkpointId, string? code, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var now = clock.GetUtcNow();
            var (round, checkpoint) = await HoldNextAsync(active, grants, id, checkpointId, now, token);
            if (!await reader.IsResponsibleAsync(checkpoint, grants, active.UserId, token))
            {
                throw InspectionRefusals.Forbidden();
            }

            if (await context.Inspections.AnyAsync(
                row => row.RoundCheckpointId == checkpointId && row.Status == InspectionStatus.Open, token))
            {
                throw InspectionRefusals.AlreadyOpen();
            }

            await cleaning.AdmitAsync(round, checkpoint, code, active.UserId, now, token);
            await patrols.AdmitAsync(round, checkpoint, code, active.UserId, now, token);

            round.StartedAt ??= now;
            var inspection = new Inspection
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = round.FacilityId,
                ProcedureVersionId = checkpoint.ProcedureVersionId,
                RoundCheckpointId = checkpointId,
                LocationId = await places.FindAsync(round.FacilityId, checkpoint.LocationId, checkpoint.AssetId, token),
                AssetId = checkpoint.AssetId,
                AssigneeId = checkpoint.AssigneeId,
                DueAt = round.DueAt,
                StartedAt = now,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            context.Add(inspection);
            events.Audit("inspection.created", Inspection.Subject, inspection.Id, active.UserId, new { roundId = id });
            idempotency.Complete(key, $"{collection}/{inspection.Id}");
            await context.SaveOrRejectAsync("inspection.already_open", token);
            return await inspectionReader.DescribeAsync(inspection, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Goes on without an inspection of the next checkpoint. An open one is cancelled with the same reason.</summary>
    public Task<InspectionRoundDetails> SettleAsync(
        ActiveSession active, Guid id, Guid checkpointId, CheckpointSettlement settlement, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        SettleAsync(
            active, id, checkpointId, settlement, key, location, static (_, details, _) => Task.FromResult(details),
            cancellationToken);

    /// <param name="describe">Makes the answer inside the same transaction.</param>
    internal Task<TDetails> SettleAsync<TDetails>(
        ActiveSession active, Guid id, Guid checkpointId, CheckpointSettlement settlement, WriteKey? key, string location,
        Func<IReadOnlyCollection<AccessGrant>, InspectionRoundDetails, CancellationToken, Task<TDetails>> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(settlement);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", settlement.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var now = clock.GetUtcNow();
            var (round, checkpoint) = await HoldNextAsync(active, grants, id, checkpointId, now, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, round.FacilityId)
                && !await reader.IsResponsibleAsync(checkpoint, grants, active.UserId, token))
            {
                throw InspectionRefusals.Forbidden();
            }

            await cleaning.RequireLeftOutAsync(round, settlement.Outcome, token);
            await patrols.RequireLeftOutAsync(round, settlement.Outcome, token);
            round.StartedAt ??= now;
            checkpoint.Outcome = settlement.Outcome;
            checkpoint.OutcomeReason = settlement.Reason.Trim();
            checkpoint.OutcomeBy = active.UserId;
            checkpoint.OutcomeAt = now;
            await inspections.CancelForCheckpointAsync(checkpoint, active.UserId, token);
            events.Audit(
                "inspection_round.checkpoint_settled", InspectionRound.Subject, id, active.UserId,
                new { checkpointId, outcome = settlement.Outcome.ToString() });
            await closing.CloseWhenSettledAsync(round, active.UserId, now, token);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await describe(grants, await reader.DescribeAsync(round, grants, active.UserId, token), token);
        }, cancellationToken);
    }

    private async Task<(InspectionRound Round, InspectionRoundCheckpoint Checkpoint)> HoldNextAsync(
        ActiveSession active, IReadOnlyCollection<AccessGrant> grants, Guid id, Guid checkpointId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Before the round, because the sweep that makes up for a missed round holds this row while it refers to the round.
        await context.LockCleaningRoundAsync(id, cancellationToken);
        await context.LockPatrolRoundAsync(id, cancellationToken);
        await context.LockRoundAsync(id, cancellationToken);
        var round = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        if (!await context.InspectionRoundCheckpoints.AnyAsync(
            row => row.Id == checkpointId && row.RoundId == id, cancellationToken))
        {
            throw InspectionRefusals.NotFound();
        }

        // Whoever waited for the sweep has read the time before the window ended, but another round makes up for this one now.
        if (round.IsMissed(now) || (round.StartedAt is null
            && await context.CleaningRounds.AnyAsync(row => row.RepeatsRoundId == id, cancellationToken)))
        {
            throw InspectionRefusals.RoundMissed();
        }

        var next = await reader.FindNextAsync(id, cancellationToken);
        return next?.Id == checkpointId ? (round, next) : throw InspectionRefusals.NotNext();
    }
}
