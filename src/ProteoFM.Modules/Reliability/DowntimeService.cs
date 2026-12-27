using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

public record DowntimeInput
{
    public required bool IsPlanned { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Null while the asset still stands still.</summary>
    public DateTimeOffset? EndedAt { get; init; }

    /// <summary>Only for a downtime that nobody planned.</summary>
    public Guid? FailureModeId { get; init; }

    public required string Reason { get; init; }

    public string? Effect { get; init; }

    public string? RootCause { get; init; }

    /// <summary>Work on the same asset.</summary>
    public Guid? WorkOrderId { get; init; }
}

public sealed record DowntimeEnd
{
    public required int Version { get; init; }

    public required DateTimeOffset EndedAt { get; init; }

    /// <summary>What is left out here stays as it was recorded.</summary>
    public Guid? FailureModeId { get; init; }

    public string? Effect { get; init; }

    public string? RootCause { get; init; }
}

/// <summary>All values as they should have been, not only the changed ones.</summary>
public sealed record DowntimeCorrectionInput : DowntimeInput
{
    public required int Version { get; init; }

    /// <summary>Why the values were wrong. It stays in the history together with them.</summary>
    public required string CorrectionReason { get; init; }
}

/// <summary>Records when an asset stood still. Nothing here changes work, and no work changes anything here.</summary>
public sealed class DowntimeService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    AssetReader assets, WorkOrderReader work, DowntimeReader reader, TimeProvider clock)
{
    /// <summary>The database refuses a second open downtime of an asset, also for two requests at the same moment.</summary>
    private const string AlreadyOpen = "downtime.already_open";

    public Task<DowntimeItem> RecordAsync(
        ActiveSession active, Guid assetId, DowntimeInput request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        RejectedException.ThrowIfAny(Check(request));
        return WriteAsync(active, Permission.ViewWorkOrders, assetId, key, collection, async (asset, grants, token) =>
        {
            if (!asset.IsActive)
            {
                throw new RejectedException(RejectionKind.Conflict, "asset.inactive");
            }

            if (asset.SampleSetId is not null)
            {
                throw WorkOrderRefusals.SampleNotAllowed();
            }

            var downtime = new Downtime
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = asset.Id,
                IsPlanned = request.IsPlanned,
                StartedAt = DatabaseClock.ToStored(request.StartedAt),
                Reason = request.Reason.Trim(),
                RecordedBy = active.UserId,
                RecordedAt = clock.GetUtcNow(),
            };
            await ApplyAsync(active, downtime, request, grants, token);
            if (downtime.EndedAt is null && await context.Downtimes.AnyAsync(
                row => row.AssetId == asset.Id && row.EndedAt == null, token))
            {
                throw new RejectedException(RejectionKind.Conflict, AlreadyOpen);
            }

            context.Add(downtime);
            events.Audit("downtime.recorded", Downtime.Subject, downtime.Id, active.UserId, new { AssetId = asset.Id });
            return downtime;
        }, cancellationToken);
    }

    /// <summary>The asset runs again. What people know only now can be added at the same time.</summary>
    public Task<DowntimeItem> EndAsync(
        ActiveSession active, Guid assetId, Guid id, DowntimeEnd request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        CheckNotes(errors, request.Effect, request.RootCause);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, Permission.ViewWorkOrders, assetId, key, collection, async (asset, _, token) =>
        {
            var downtime = await FindAsync(asset, id, token);
            if (downtime.EndedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "downtime.already_ended");
            }

            CheckVersion(downtime, request.Version);
            await SetFailureModeAsync(downtime, request.FailureModeId ?? downtime.FailureModeId, token);
            SetEnd(downtime, request.EndedAt);
            downtime.EndedBy = active.UserId;
            downtime.Effect = Trimmed(request.Effect) ?? downtime.Effect;
            downtime.RootCause = Trimmed(request.RootCause) ?? downtime.RootCause;
            downtime.Version++;
            events.Audit("downtime.ended", Downtime.Subject, id, active.UserId, new { AssetId = asset.Id });
            return downtime;
        }, cancellationToken);
    }

    /// <summary>Replaces the values and keeps the ones before, with the reason.</summary>
    public Task<DowntimeItem> CorrectAsync(
        ActiveSession active, Guid assetId, Guid id, DowntimeCorrectionInput request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = Check(request);
        errors.CheckText("correctionReason", request.CorrectionReason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, Permission.ManageAssets, assetId, key, collection, async (asset, grants, token) =>
        {
            var downtime = await FindAsync(asset, id, token);
            CheckVersion(downtime, request.Version);
            context.Add(new DowntimeCorrection
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                DowntimeId = id,
                IsPlanned = downtime.IsPlanned,
                StartedAt = downtime.StartedAt,
                EndedAt = downtime.EndedAt,
                FailureModeId = downtime.FailureModeId,
                Reason = downtime.Reason,
                Effect = downtime.Effect,
                RootCause = downtime.RootCause,
                WorkOrderId = downtime.WorkOrderId,
                CorrectionReason = request.CorrectionReason.Trim(),
                CorrectedBy = active.UserId,
                CorrectedAt = clock.GetUtcNow(),
            });
            var wasOpen = downtime.EndedAt is null;
            downtime.IsPlanned = request.IsPlanned;
            downtime.StartedAt = DatabaseClock.ToStored(request.StartedAt);
            downtime.Reason = request.Reason.Trim();
            await ApplyAsync(active, downtime, request, grants, token);
            downtime.EndedBy = downtime.EndedAt is null ? null : wasOpen ? active.UserId : downtime.EndedBy;
            downtime.Version++;
            events.Audit("downtime.corrected", Downtime.Subject, id, active.UserId, new { AssetId = asset.Id });
            return downtime;
        }, cancellationToken);
    }

    private static Dictionary<string, string[]> Check(DowntimeInput request)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        CheckNotes(errors, request.Effect, request.RootCause);
        return errors;
    }

    private static void CheckNotes(Dictionary<string, string[]> errors, string? effect, string? rootCause)
    {
        errors.CheckOptionalText("effect", effect, Lengths.Comment);
        errors.CheckOptionalText("rootCause", rootCause, Lengths.Comment);
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static void CheckVersion(Downtime downtime, int version)
    {
        if (downtime.Version != version)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
    }

    private async Task<Downtime> FindAsync(Asset asset, Guid id, CancellationToken cancellationToken) =>
        await context.Downtimes.SingleOrDefaultAsync(row => row.Id == id && row.AssetId == asset.Id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    /// <summary>Checks and sets everything that depends on other values or records.</summary>
    private async Task ApplyAsync(
        ActiveSession active, Downtime downtime, DowntimeInput request, IReadOnlyCollection<AccessGrant> grants,
        CancellationToken cancellationToken)
    {
        if (downtime.StartedAt > clock.GetUtcNow())
        {
            throw new RejectedException(RejectionKind.Invalid, "downtime.in_future");
        }

        SetEnd(downtime, request.EndedAt);
        await SetFailureModeAsync(downtime, request.FailureModeId, cancellationToken);
        await SetWorkAsync(active, downtime, request.WorkOrderId, grants, cancellationToken);
        downtime.Effect = Trimmed(request.Effect);
        downtime.RootCause = Trimmed(request.RootCause);
    }

    private void SetEnd(Downtime downtime, DateTimeOffset? endedAt)
    {
        downtime.EndedAt = endedAt is { } end ? DatabaseClock.ToStored(end) : null;
        if (downtime.EndedAt > clock.GetUtcNow())
        {
            throw new RejectedException(RejectionKind.Invalid, "downtime.in_future");
        }

        if (downtime.EndedAt <= downtime.StartedAt)
        {
            throw new RejectedException(RejectionKind.Invalid, "downtime.end_before_start");
        }
    }

    /// <summary>An inactive failure mode can stay where it is, but cannot be chosen.</summary>
    private async Task SetFailureModeAsync(Downtime downtime, Guid? modeId, CancellationToken cancellationToken)
    {
        var isKept = modeId == downtime.FailureModeId;
        if (modeId is not null && (downtime.IsPlanned || !await context.FailureModes.AnyAsync(
            row => row.Id == modeId && (row.IsActive || isKept), cancellationToken)))
        {
            throw FieldChecks.NotSupported("failureModeId");
        }

        downtime.FailureModeId = modeId;
    }

    /// <summary>
    /// Work can be linked when it is on the same asset and the person may see it. A link that the person cannot see
    /// stays, because the person does not know that a correction would remove it.
    /// </summary>
    private async Task SetWorkAsync(
        ActiveSession active, Downtime downtime, Guid? workId, IReadOnlyCollection<AccessGrant> grants,
        CancellationToken cancellationToken)
    {
        if (workId == downtime.WorkOrderId)
        {
            return;
        }

        var visible = work.Visible(grants, active.UserId);
        if (workId is null)
        {
            downtime.WorkOrderId =
                await visible.AnyAsync(row => row.Id == downtime.WorkOrderId, cancellationToken)
                    ? null
                    : downtime.WorkOrderId;
            return;
        }

        if (!await visible.AnyAsync(
            row => row.Id == workId && row.AssetId == downtime.AssetId && row.SampleSetId == null, cancellationToken))
        {
            throw FieldChecks.NotSupported("workOrderId");
        }

        downtime.WorkOrderId = workId;
    }

    private Task<DowntimeItem> WriteAsync(
        ActiveSession active, Permission permission, Guid assetId, WriteKey? key, string collection,
        Func<Asset, IReadOnlyCollection<AccessGrant>, CancellationToken, Task<Downtime>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, permission, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, permission, token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            var asset = await assets.FindAsync(scope, assetId, token);
            var downtime = await change(asset, grants, token);
            idempotency.Complete(key, $"{collection}/{downtime.Id}");
            await context.SaveOrRejectAsync(AlreadyOpen, token);
            return (await reader.ToItemsAsync([downtime], grants, active.UserId, token))[0];
        }, cancellationToken);
}
