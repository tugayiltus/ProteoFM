using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Cleaning;

/// <summary>Leads through a round of cleaning, on the rounds of the inspections, and takes the check of the supervisor.</summary>
public sealed class CleaningRoundService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    InspectionRoundService service, InspectionRoundReader rounds, InspectionRoundMaker maker, CleaningRoundReader reader,
    TimeProvider clock)
{
    /// <summary>Starts a round by hand.</summary>
    public async Task<CleaningRoundDetails> StartAsync(
        ActiveSession active, Guid programId, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return await service.StartAsync(
            active, programId, key, collection, (grants, round, token) =>
                reader.DescribeAsync(grants, active.UserId, round, token),
            cancellationToken);
    }

    /// <summary>Confirms that the person is at the next place, and opens its inspection in the same step.</summary>
    public Task<InspectionDetails> ConfirmAsync(
        ActiveSession active, Guid id, Guid checkpointId, CleaningArrival arrival, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", arrival.Code, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return service.OpenAsync(active, id, checkpointId, arrival.Code, key, collection, cancellationToken);
    }

    /// <summary>Leaves the next place out. The end of the round then makes a round that makes up for it.</summary>
    public Task<CleaningRoundDetails> LeaveOutAsync(
        ActiveSession active, Guid id, Guid checkpointId, CleaningOmission omission, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(omission);
        return service.SettleAsync(
            active, id, checkpointId, new CheckpointSettlement(CheckpointOutcome.LeftOut, omission.Reason), key, location,
            (grants, round, token) => reader.DescribeAsync(grants, active.UserId, round, token), cancellationToken);
    }

    /// <summary>Accepts a finished round, or has some of its places cleaned again in a round that begins now.</summary>
    public Task<CleaningRoundDetails> CheckAsync(
        ActiveSession active, Guid id, CleaningDecision decision, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(decision);
        Validate(decision);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockCleaningRoundAsync(id, token);
            var round = await rounds.FindAsync(grants, active.UserId, id, token);
            var cleaning = await context.CleaningRounds.SingleOrDefaultAsync(row => row.RoundId == id, token)
                ?? throw InspectionRefusals.NotFound();
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, round.FacilityId))
            {
                throw InspectionRefusals.Forbidden();
            }

            if (round.FinishedAt is null || await context.CleaningChecks.AnyAsync(row => row.RoundId == id, token))
            {
                throw CleaningRefusals.NotToCheck();
            }

            if (await reader.HasCleanedAsync(id, active.UserId, token))
            {
                throw CleaningRefusals.OwnWork();
            }

            var now = clock.GetUtcNow();
            if (decision.Verdict == CleaningVerdict.CleanAgain)
            {
                await RepeatAsync(round, cleaning, decision.CheckpointIds, active.UserId, now, token);
            }

            context.Add(new CleaningCheck
            {
                TenantId = round.TenantId,
                RoundId = id,
                FacilityId = round.FacilityId,
                Verdict = decision.Verdict,
                Reason = string.IsNullOrWhiteSpace(decision.Reason) ? null : decision.Reason.Trim(),
                CheckedBy = active.UserId,
                CheckedAt = now,
            });
            events.Audit(
                "cleaning.round_checked", InspectionRound.Subject, id, active.UserId,
                new { verdict = decision.Verdict.ToString() });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("cleaning.not_to_check", token);
            return await reader.DescribeAsync(
                grants, active.UserId, await rounds.DescribeAsync(round, grants, active.UserId, token), token);
        }, cancellationToken);
    }

    private static void Validate(CleaningDecision decision)
    {
        var errors = new Dictionary<string, string[]>();
        if (decision.Verdict == CleaningVerdict.CleanAgain)
        {
            errors.CheckText("reason", decision.Reason, Lengths.Reason);
            if (decision.CheckpointIds is not { Count: > 0 })
            {
                errors["checkpointIds"] = ["required"];
            }
        }
        else
        {
            errors.CheckOptionalText("reason", decision.Reason, Lengths.Reason);
            if (decision.CheckpointIds is { Count: > 0 })
            {
                errors["checkpointIds"] = ["invalid"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>Only places that were cleaned can be cleaned again. One that was left out has a round of its own.</summary>
    private async Task RepeatAsync(
        InspectionRound round, CleaningRound cleaning, IReadOnlyList<Guid> checkpointIds, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var asked = checkpointIds.Distinct().ToList();
        var stops = await context.InspectionRoundCheckpoints
            .Where(row => row.RoundId == round.Id && row.Outcome == null && asked.Contains(row.Id))
            .OrderBy(row => row.Position).ToListAsync(cancellationToken);
        if (stops.Count != asked.Count)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed")
            {
                Errors = new Dictionary<string, string[]> { ["checkpointIds"] = ["invalid"] },
            };
        }

        var program = await context.InspectionPrograms.SingleAsync(row => row.Id == round.ProgramId, cancellationToken);
        maker.Repeat(program, cleaning, stops, CleaningRepeat.CleanAgain, userId, now);
    }
}
