using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reports;

/// <param name="Name">The name of the schedule at that time.</param>
/// <param name="LastError">The kind of the last failure. Only for the owner.</param>
/// <param name="NextTryAt">When a failed delivery is tried again without anybody.</param>
/// <param name="ExpiresAt">The end of the link.</param>
/// <param name="RecipientName">Null for somebody who left.</param>
/// <param name="IsOwn">The reader planned it and can repeat or cancel it.</param>
/// <param name="CanDownload">The reader is the recipient and the link still works.</param>
/// <param name="Version">Has to come back with the next change.</param>
public sealed record ReportRunItem(
    Guid Id, Guid ScheduleId, string Name, string ReportId, string ReportName, ReportFormat Format, DateOnly PeriodFrom,
    DateOnly PeriodTo, ReportRunState State, int Attempts, string? LastError, DateTimeOffset? NextTryAt,
    DateTimeOffset CreatedAt, DateTimeOffset? SentAt, DateTimeOffset? ExpiresAt, DateTimeOffset? DownloadedAt,
    string? RecipientName, bool IsOwn, bool CanDownload, int Version);

/// <summary>
/// The history of the planned reports, and the file behind a link. The file is written at the download, so it holds what the
/// recipient may see at that moment, and nobody else gets it (ADR-0073).
/// </summary>
public sealed class ReportRunService(
    ProteoDbContext context, OrganizationAccess access, ReportFileService files, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    /// <param name="scheduleId">Only the runs of one schedule, or null for all that the person planned or gets.</param>
    public Task<Page<ReportRunItem>> ListAsync(
        ActiveSession active, Guid? scheduleId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            ReportBoardService.RequireReports(grants);
            var rows = context.ReportRuns.AsNoTracking()
                .Where(row => (row.OwnerId == active.UserId || row.RecipientId == active.UserId)
                    && (scheduleId == null || row.ScheduleId == scheduleId));
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ReportRunItem>(await DescribeAsync(active, found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Tries a delivery again that failed, or that was refused before the recipient got the right back.</summary>
    public Task<ReportRunItem> RetryAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken) =>
        ChangeAsync(
            active, id, version, key, collection,
            run =>
            {
                if (run.State is not (ReportRunState.Failed or ReportRunState.Refused))
                {
                    throw Finished();
                }

                ReportDelivery.Repeat(events, run);
            },
            cancellationToken);

    /// <summary>Stops a delivery. A link that was sent does not work any more.</summary>
    public Task<ReportRunItem> CancelAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken) =>
        ChangeAsync(
            active, id, version, key, collection,
            run =>
            {
                if (run.State is ReportRunState.Cancelled or ReportRunState.Refused)
                {
                    throw Finished();
                }

                Cancel(run);
            },
            cancellationToken);

    /// <param name="language">The language that is open in the app. It counts only when the schedule names none.</param>
    public Task<ExportedFile> DownloadAsync(
        ActiveSession active, Guid id, string? language, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var run = await context.ReportRuns
                    .SingleOrDefaultAsync(row => row.Id == id && row.RecipientId == active.UserId, token)
                ?? throw NotFound();
            var now = clock.GetUtcNow();
            if (!IsOpen(run, now))
            {
                throw new RejectedException(RejectionKind.Conflict, "report_run.expired");
            }

            // Refuses a recipient whose right was removed after the message.
            var file = await files.WriteAsync(
                active, grants, run.ReportId, run.Filter, run.Format, run.Language ?? language, token);
            if (run.DownloadedAt is null)
            {
                run.DownloadedAt = now;
                await context.SaveOrRejectAsync("version.conflict", token);
            }

            return file;
        }, cancellationToken);
    }

    internal static void Cancel(ReportRun run)
    {
        run.State = ReportRunState.Cancelled;
        run.NextTryAt = null;
        run.Version++;
    }

    private static bool IsOpen(ReportRun run, DateTimeOffset now) => run.State is ReportRunState.Sent && run.ExpiresAt > now;

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static RejectedException Finished() => new(RejectionKind.Conflict, "report_run.finished");

    private Task<ReportRunItem> ChangeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, Action<ReportRun> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            ReportBoardService.RequireReports(grants);
            await idempotency.EnterAsync(key, token);
            var run = await context.ReportRuns
                    .SingleOrDefaultAsync(row => row.Id == id && row.OwnerId == active.UserId, token)
                ?? throw NotFound();
            if (run.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            change(run);
            idempotency.Complete(key, $"{collection}/{run.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync(active, [run], token))[0];
        }, cancellationToken);
    }

    private async Task<IReadOnlyList<ReportRunItem>> DescribeAsync(
        ActiveSession active, IReadOnlyList<ReportRun> rows, CancellationToken cancellationToken)
    {
        var texts = ReportTexts.Languages[active.LanguageFor(null)];
        var now = clock.GetUtcNow();
        var people = rows.Select(row => row.RecipientId).Distinct().ToList();
        var names = await context.MemberProfiles.Where(profile => people.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var isOwn = row.OwnerId == active.UserId;
                return new ReportRunItem(
                    row.Id, row.ScheduleId, row.Name, row.ReportId, texts.Reports[row.ReportId].Name, row.Format,
                    row.PeriodFrom, row.PeriodTo, row.State, row.Attempts, isOwn ? row.LastError : null, row.NextTryAt,
                    row.CreatedAt, row.SentAt, row.ExpiresAt, row.DownloadedAt, names.GetValueOrDefault(row.RecipientId),
                    isOwn, row.RecipientId == active.UserId && IsOpen(row, now), row.Version);
            }),
        ];
    }
}
