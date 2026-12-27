using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>Files that were sent for the form of a request or for a message, while that itself was not sent.</summary>
internal static class UnusedAnswerFiles
{
    /// <summary>How long a file waits for its request or its message.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    /// <summary>
    /// Deletes the records that are still unused at this moment. A file that a request or a message takes at the same time stays, and
    /// so does its content. The caller saves the events.
    /// </summary>
    /// <returns>The number of deleted records.</returns>
    public static async Task<int> RemoveUnusedAnswersAsync(
        this ProteoDbContext context, EventRecorder events, Guid[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return 0;
        }

        var removed = await context.Files.FromSql(
            $"""
            DELETE FROM org.files
            WHERE tenant_id = platform.current_tenant_id() AND id = ANY({ids})
                AND purpose IN ({nameof(FilePurpose.Answer)}, {nameof(FilePurpose.MessageDraft)})
            RETURNING *
            """).IgnoreQueryFilters().AsNoTracking().ToListAsync(cancellationToken);
        removed.ForEach(events.PublishRemoval);
        return removed.Count;
    }

    /// <summary>Tells the worker that the content has to go, because the record is gone.</summary>
    public static void PublishRemoval(this EventRecorder events, StoredFile file) =>
        events.Publish(FileService.DeletedEvent, $"{file.Id}", new
        {
            schema = 1,
            fileId = file.Id,

            // Nobody can open a refused file, but its content stays for the whole time of the quarantine.
            keepUntil = file.ScanState == FileScanState.Refused ? file.ActionDueAt : null,
        });
}
