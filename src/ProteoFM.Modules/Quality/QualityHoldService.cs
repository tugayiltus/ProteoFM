using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Quality;

/// <summary>
/// Records that a batch stands apart, and what the authorized person decided about it. Both are entries of their own that
/// nobody changes, and the primary key of each lets only the first one in.
/// </summary>
public sealed class QualityHoldService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, QualityHoldReader reader,
    EventRecorder events, TimeProvider clock)
{
    public Task<QualityHoldDetails> ConfirmIsolationAsync(
        ActiveSession active, Guid id, HoldIsolationInput input, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("place", input.Place, Lengths.Name);
        errors.CheckOptionalText("note", input.Note, Lengths.Reason);
        Refuse(errors);
        return WriteAsync(active, id, key, location, QualityHoldRefusals.AlreadyIsolated, async (hold, grants, token) =>
        {
            if (!await reader.MayConfirmAsync(hold, grants, active.UserId, token))
            {
                throw QualityHoldRefusals.Forbidden();
            }

            await RequireOpenAsync(id, token);
            if (await IsIsolatedAsync(id, token))
            {
                throw QualityHoldRefusals.IsolatedBefore();
            }

            context.Add(new QualityHoldIsolation
            {
                TenantId = active.TenantId,
                HoldId = id,
                Place = input.Place!.Trim(),
                Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim(),
                ConfirmedBy = active.UserId,
                ConfirmedAt = clock.GetUtcNow(),
            });
            events.Audit("quality_hold.isolated", QualityHold.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>A batch is released only after somebody confirmed that it stood apart. It can always be rejected.</summary>
    public Task<QualityHoldDetails> DecideAsync(
        ActiveSession active, Guid id, HoldDecisionInput input, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        if (!Enum.IsDefined(input.Outcome))
        {
            throw FieldChecks.NotSupported("outcome");
        }

        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", input.Reason, Lengths.Reason);
        Refuse(errors);
        return WriteAsync(active, id, key, location, QualityHoldRefusals.AlreadyDecided, async (hold, grants, token) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.DecideQualityHolds, hold.FacilityId))
            {
                throw QualityHoldRefusals.Forbidden();
            }

            await RequireOpenAsync(id, token);
            if (input.Outcome == HoldOutcome.Released && !await IsIsolatedAsync(id, token))
            {
                throw QualityHoldRefusals.NotIsolated();
            }

            context.Add(new QualityHoldDecision
            {
                TenantId = active.TenantId,
                HoldId = id,
                Outcome = input.Outcome,
                Reason = input.Reason!.Trim(),
                DecidedBy = active.UserId,
                DecidedAt = clock.GetUtcNow(),
            });
            events.Audit(
                "quality_hold.decided", QualityHold.Subject, id, active.UserId, new { Outcome = input.Outcome.ToString() });
        }, cancellationToken);
    }

    private static void Refuse(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed") { Errors = errors };
        }
    }

    private Task<bool> IsIsolatedAsync(Guid id, CancellationToken cancellationToken) =>
        context.QualityHoldIsolations.AnyAsync(entry => entry.HoldId == id, cancellationToken);

    private async Task RequireOpenAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await context.QualityHoldDecisions.AnyAsync(entry => entry.HoldId == id, cancellationToken))
        {
            throw QualityHoldRefusals.Decided();
        }
    }

    private Task<QualityHoldDetails> WriteAsync(
        ActiveSession active, Guid id, WriteKey? key, string location, string duplicateCode,
        Func<QualityHold, IReadOnlyCollection<AccessGrant>, CancellationToken, Task> write, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var hold = await reader.FindAsync(grants, active.UserId, id, token);
            await write(hold, grants, token);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(duplicateCode, token);
            return await reader.DescribeAsync(hold, grants, active.UserId, token);
        }, cancellationToken);
}
