using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Assistance;

internal static class TranscriptQueries
{
    /// <summary>How long a recording waits for its request.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>Holds the words until the transaction ends.</summary>
    /// <returns>False when they are gone.</returns>
    public static async Task<bool> LockTranscriptAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        (await context.Database.SqlQuery<Guid>(
            $"SELECT id AS \"Value\" FROM org.transcripts WHERE id = {id} FOR UPDATE").ToListAsync(cancellationToken)).Count > 0;

    /// <summary>
    /// Deletes recordings with their words. One that becomes a request at the same moment stays. The caller saves the events.
    /// </summary>
    /// <param name="context">The database of the organization.</param>
    /// <param name="events">Tells the worker that the content has to go.</param>
    /// <param name="ids">The transcripts.</param>
    /// <param name="withSent">True also deletes those of sent requests. The request keeps its description.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    /// <returns>The number of deleted recordings.</returns>
    public static async Task<int> RemoveTranscriptsAsync(
        this ProteoDbContext context, EventRecorder events, Guid[] ids, bool withSent, CancellationToken cancellationToken)
    {
        if (ids.Length == 0)
        {
            return 0;
        }

        var held = await context.Database.SqlQuery<Guid>(
            $"""
            SELECT id AS "Value" FROM org.transcripts
            WHERE tenant_id = platform.current_tenant_id() AND id = ANY({ids}) AND ({withSent} OR work_order_id IS NULL)
            ORDER BY id FOR UPDATE
            """).ToListAsync(cancellationToken);
        var fileIds = await context.Transcripts.Where(row => held.Contains(row.Id) && row.FileId != null)
            .Select(row => row.FileId!.Value).ToListAsync(cancellationToken);
        await context.Transcripts.Where(row => held.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        var files = await context.Files.Where(row => fileIds.Contains(row.Id)).AsNoTracking().ToListAsync(cancellationToken);
        await context.Files.Where(row => fileIds.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        files.ForEach(events.PublishRemoval);
        return held.Count;
    }
}
