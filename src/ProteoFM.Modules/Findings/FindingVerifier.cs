using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Findings;

/// <param name="Version">The version that the person saw.</param>
public sealed record FindingVerdict(
    [property: JsonRequired] int Version, [property: JsonRequired] bool Passed, string Reason);

/// <param name="Version">The version that the person saw.</param>
public sealed record FindingReopening([property: JsonRequired] int Version, string Reason);

/// <summary>Closes a finding after a second person has seen the correction, and opens it again.</summary>
public sealed class FindingVerifier(
    ProteoDbContext context, EventRecorder events, FindingReader reader, FindingWriter writer, FindingNotifier notifier,
    LastControls lastControls, TimeProvider clock)
{
    public Task<FindingDetails> VerifyAsync(
        ActiveSession active, Guid id, FindingVerdict verdict, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(verdict);
        CheckReason(verdict.Reason);
        return writer.ChangeAsync(active, id, verdict.Version, key, location, async (row, grants, token) =>
        {
            FindingService.RequirePlanner(row, grants);
            if (row.State != FindingState.AwaitingVerification)
            {
                throw FindingRefusals.WrongState();
            }

            if (!await reader.IsIndependentAsync(row, active.UserId, token))
            {
                throw FindingRefusals.NotIndependent();
            }

            if (verdict.Passed)
            {
                // The reviewer can have returned the corrective work after the correction was handed over.
                await FindingService.RequireOrderDoneAsync(context, row, token);
            }

            var outcome = verdict.Passed ? VerificationOutcome.Passed : VerificationOutcome.Failed;
            var decidedAt = await DecideAsync(row, outcome, verdict.Reason, active.UserId, token);
            row.ClosedAt = verdict.Passed ? decidedAt : null;
            row.State = verdict.Passed ? FindingState.Closed : FindingState.Reopened;
            events.Audit(
                verdict.Passed ? "finding.verified" : "finding.verification_failed", Finding.Subject, id, active.UserId);
            if (verdict.Passed)
            {
                await lastControls.RepeatAsync(row, active.UserId, token);
            }
            else
            {
                await OweAgainAsync(row, active.UserId, token);
            }
        }, cancellationToken);
    }

    public Task<FindingDetails> ReopenAsync(
        ActiveSession active, Guid id, FindingReopening reopening, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(reopening);
        CheckReason(reopening.Reason);
        return writer.ChangeAsync(active, id, reopening.Version, key, location, async (row, grants, token) =>
        {
            FindingService.RequirePlanner(row, grants);
            if (row.State != FindingState.Closed)
            {
                throw FindingRefusals.WrongState();
            }

            await DecideAsync(row, VerificationOutcome.Reopened, reopening.Reason, active.UserId, token);
            row.ClosedAt = null;
            row.State = FindingState.Reopened;
            events.Audit("finding.reopened", Finding.Subject, id, active.UserId);
            await OweAgainAsync(row, active.UserId, token);
        }, cancellationToken);
    }

    private static void CheckReason(string? reason)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>The correction is owed until the same due time, so its notices go on where they stopped.</summary>
    private Task OweAgainAsync(Finding row, Guid userId, CancellationToken cancellationToken)
    {
        FindingSchedule.Follow(row);
        return notifier.TellResponsibleAsync(row, NotificationKind.FindingReopened, userId, cancellationToken);
    }

    private async Task<DateTimeOffset> DecideAsync(
        Finding row, VerificationOutcome outcome, string reason, Guid userId, CancellationToken cancellationToken)
    {
        var correctionId = await context.FindingCorrections.Where(entry => entry.FindingId == row.Id)
            .OrderByDescending(entry => entry.CorrectedAt).ThenByDescending(entry => entry.Id).Select(entry => entry.Id)
            .FirstAsync(cancellationToken);
        var now = clock.GetUtcNow();
        context.Add(new FindingVerification
        {
            Id = Guid.CreateVersion7(),
            TenantId = row.TenantId,
            FindingId = row.Id,
            CorrectionId = correctionId,
            Outcome = outcome,
            Reason = reason.Trim(),
            DecidedBy = userId,
            DecidedAt = now,
        });
        return now;
    }
}
