using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

/// <param name="File">The recording, or null after a refused one was removed. Its content comes from the address of the files.</param>
/// <param name="MachineText">What the server heard.</param>
/// <param name="Text">What the person wants to say.</param>
/// <param name="RequestId">The request that it became, or null while it is a draft.</param>
public sealed record TranscriptItem(
    Guid Id, FileItem? File, string Language, AssistanceState State, string? MachineText, string? Text, Guid? RequestId,
    DateTimeOffset CreatedAt, int Version);

public sealed record TranscriptChange(
    [property: JsonRequired] string Text, [property: JsonRequired] int Version);

/// <param name="Request">The request as the person confirmed it. Its description holds the corrected words.</param>
public sealed record TranscriptConfirmation(
    [property: JsonRequired] int Version, [property: JsonRequired] NewRequest Request);

/// <summary>Turns a recording into the draft of a request. Only its person sees it until the request is sent (ADR-0080).</summary>
public sealed class TranscriptService(
    ProteoDbContext context, OrganizationAccess access, FileService files, RequestService requests, WorkOrderReader workOrders,
    AssistanceGate gate, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    /// <summary>Of one person at the same time. Nothing gives way by itself, because a draft must not get lost.</summary>
    internal const int MostDrafts = 10;

    internal const string Subject = "transcript";

    /// <param name="categoryId">What the recording is about. Without it, only an organization that sends everything sends it.</param>
    public async Task<TranscriptItem> AddAsync(
        ActiveSession active, Upload upload, string? language, Guid? categoryId, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("language", language, Lengths.Locale);
        RejectedException.ThrowIfAny(errors);
        if (language is null || !Languages.IsSupported(language))
        {
            throw FieldChecks.NotSupported("language");
        }

        await access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            FileService.CheckType(upload, FilePurpose.Recording);
            await idempotency.EnterAsync(key, token);
            await CheckNewAsync(active, categoryId, token);
            return true;
        }, cancellationToken);
        return await files.KeepRecordingAsync(active, upload, (file, token) =>
            access.ExecuteAsync(active, Permission.CreateRequests, async (_, inner) =>
            {
                await idempotency.EnterAsync(key, inner);
                var lockName = $"transcripts:{active.TenantId}:{active.UserId}";
                await context.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({lockName}, 0))", inner);
                await CheckNewAsync(active, categoryId, inner);
                var row = new Transcript
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    FileId = file.Id,
                    Language = language!,
                    State = await gate.CheckAsync(
                        AssistanceService.Transcription, await gate.IsOpenAsync(categoryId, inner), inner),
                    CreatedBy = active.UserId,
                    CreatedAt = clock.GetUtcNow(),
                };
                context.Add(file);
                context.Add(row);
                if (row.State == AssistanceState.Waiting)
                {
                    events.Publish(
                        TranscriptDelivery.RequestedEvent, $"{row.Id}",
                        new TranscriptRequested(TranscriptRequested.CurrentSchema, row.Id, categoryId));
                }

                events.Audit("transcript.created", Subject, row.Id, active.UserId);
                idempotency.Complete(key, $"{collection}/{row.Id}");
                await context.SaveChangesAsync(inner);
                return await DescribeAsync(row, inner);
            }, token), cancellationToken);
    }

    /// <summary>Its person reads the draft. Whoever sees the request that it became sees what was said, too.</summary>
    public Task<TranscriptItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await context.Transcripts.AsNoTracking().SingleOrDefaultAsync(found => found.Id == id, token);
            return row is not null && await MayReadAsync(context, workOrders, row, grants, active.UserId, token)
                ? await DescribeAsync(row, token)
                : throw NotFound();
        }, cancellationToken);

    /// <summary>The recording behind a request.</summary>
    /// <returns>Null for work that the person sees and that began without a recording.</returns>
    public Task<TranscriptItem?> ReadOfWorkAsync(ActiveSession active, Guid workOrderId, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync<TranscriptItem?>(active, async (grants, token) =>
        {
            var row = await context.Transcripts.AsNoTracking()
                .SingleOrDefaultAsync(found => found.WorkOrderId == workOrderId, token);
            if (row is null)
            {
                return await SeesWorkAsync(workOrders, workOrderId, grants, active.UserId, token) ? null : throw NotFound();
            }

            return await MayReadAsync(context, workOrders, row, grants, active.UserId, token)
                ? await DescribeAsync(row, token)
                : throw NotFound();
        }, cancellationToken);

    public Task<TranscriptItem> UpdateAsync(
        ActiveSession active, Guid id, TranscriptChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("text", change.Text, Lengths.Description);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var row = await HoldDraftAsync(active, id, change.Version, token);
            row.Text = change.Text.Trim();
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await DescribeAsync(row, token);
        }, cancellationToken);
    }

    public Task<bool> DeleteAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.CreateRequests, async (_, token) =>
        {
            await HoldDraftAsync(active, id, version: null, token);
            await context.RemoveTranscriptsAsync(events, [id], withSent: false, token);
            events.Audit("transcript.deleted", Subject, id, active.UserId);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    /// <summary>Makes the one request of these words. The lock makes a second confirmation see the first one.</summary>
    public Task<PortalRequest> ConfirmAsync(
        ActiveSession active, Guid id, TranscriptConfirmation confirmation, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        return requests.CreateAsync(active, confirmation.Request, key, collection, async token =>
        {
            var row = await HoldDraftAsync(active, id, confirmation.Version, token);
            return work =>
            {
                row.Text = work.Description;
                row.WorkOrderId = work.Id;
                row.Version++;
                events.Audit("transcript.confirmed", Subject, row.Id, active.UserId, new { workOrderId = work.Id });
            };
        }, cancellationToken);
    }

    /// <summary>Also decides who may hear the recording.</summary>
    internal static async Task<bool> MayReadAsync(
        ProteoDbContext context, WorkOrderReader workOrders, Transcript row, IReadOnlyCollection<AccessGrant> grants,
        Guid userId, CancellationToken cancellationToken)
    {
        if (row.CreatedBy == userId)
        {
            return AccessRules.ScopeOf(grants, Permission.CreateRequests) is not null;
        }

        return row.WorkOrderId is { } workId && await SeesWorkAsync(workOrders, workId, grants, userId, cancellationToken);
    }

    private static async Task<bool> SeesWorkAsync(
        WorkOrderReader workOrders, Guid workId, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is not null
        && await workOrders.Visible(grants, userId).AnyAsync(work => work.Id == workId, cancellationToken);

    /// <summary>Holds the draft of this person. Those of others do not exist for them.</summary>
    internal async Task<Transcript> HoldDraftAsync(
        ActiveSession active, Guid id, int? version, CancellationToken cancellationToken)
    {
        await context.LockTranscriptAsync(id, cancellationToken);
        var row = await context.Transcripts.SingleOrDefaultAsync(
            found => found.Id == id && found.CreatedBy == active.UserId, cancellationToken) ?? throw NotFound();
        if (row.WorkOrderId is not null)
        {
            throw new RejectedException(RejectionKind.Conflict, "transcript.confirmed");
        }

        return version is null || row.Version == version
            ? row
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    private async Task CheckNewAsync(ActiveSession active, Guid? categoryId, CancellationToken cancellationToken)
    {
        if (categoryId is { } category && !await context.RequestCategories.AnyAsync(
            row => row.Id == category && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("categoryId");
        }

        if (await context.Transcripts.CountAsync(
            row => row.CreatedBy == active.UserId && row.WorkOrderId == null, cancellationToken) >= MostDrafts)
        {
            throw new RejectedException(RejectionKind.Conflict, "transcript.limit");
        }
    }

    private async Task<TranscriptItem> DescribeAsync(Transcript row, CancellationToken cancellationToken)
    {
        var file = await context.Files.AsNoTracking().SingleOrDefaultAsync(found => found.Id == row.FileId, cancellationToken);
        return new TranscriptItem(
            row.Id, file is null ? null : await files.DescribeAsync(file, cancellationToken), row.Language, row.State,
            row.MachineText, row.Text, row.WorkOrderId, row.CreatedAt, row.Version);
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");
}
