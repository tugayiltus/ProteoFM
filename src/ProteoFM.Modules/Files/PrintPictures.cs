using System.Collections.Concurrent;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// One print with pictures is made at a time, because its pixels stay in memory until the PDF is written. An
/// organization makes or waits for one of them at most, so nobody can fill the queue for the others. It counts within one API
/// process, which is what an installation has.
/// </summary>
public sealed class PrintTurns : IDisposable
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(45);
    private readonly SemaphoreSlim turn = new(1);
    private readonly ConcurrentDictionary<Guid, byte> organizations = new();

    /// <returns>Ends the turn.</returns>
    /// <exception cref="RejectedException">A print of the organization is on its way, or the turn did not come in time.</exception>
    public async Task<IDisposable> TakeAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (!organizations.TryAdd(tenantId, 0))
        {
            throw Busy();
        }

        var hasTurn = false;
        try
        {
            hasTurn = await turn.WaitAsync(LongestWait, cancellationToken);
            return hasTurn ? new Turn(this, tenantId) : throw Busy();
        }
        finally
        {
            if (!hasTurn)
            {
                organizations.TryRemove(tenantId, out _);
            }
        }
    }

    public void Dispose() => turn.Dispose();

    private static RejectedException Busy() => new(RejectionKind.Unavailable, "file.busy");

    private sealed class Turn(PrintTurns turns, Guid tenantId) : IDisposable
    {
        private int isEnded;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref isEnded, 1) == 0)
            {
                turns.organizations.TryRemove(tenantId, out _);
                turns.turn.Release();
            }
        }
    }
}

/// <summary>Reads stored previews as pixels for a PDF. The caller has checked who may see the files.</summary>
public sealed class PrintPictures(IObjectStorage storage, ImageServiceClient images)
{
    /// <returns>The pictures by file. A file whose preview is gone from the store has none.</returns>
    /// <exception cref="RejectedException">The store or the image service cannot be used.</exception>
    public async Task<IReadOnlyDictionary<Guid, PicturePixels>> ReadAsync(
        Guid tenantId, IEnumerable<Guid> fileIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        var pictures = new Dictionary<Guid, PicturePixels>();
        foreach (var id in fileIds)
        {
            var stored = await storage.OpenAsync(FileService.ThumbnailKeyOf(tenantId, id), cancellationToken);
            if (stored is null)
            {
                continue;
            }

            using var preview = new MemoryStream();
            await using (stored)
            {
                await stored.CopyToAsync(preview, cancellationToken);
            }

            pictures.Add(id, await images.ReadPixelsAsync(preview.ToArray(), cancellationToken));
        }

        return pictures;
    }
}
