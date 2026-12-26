using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// One print with pictures is made at a time, because its pixels stay in memory until the PDF is written. It counts within
/// one API process, which is what an installation has.
/// </summary>
public sealed class PrintTurns : IDisposable
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(45);
    private readonly SemaphoreSlim turn = new(1);

    /// <returns>Ends the turn.</returns>
    /// <exception cref="RejectedException">The turn did not come in time.</exception>
    public async Task<IDisposable> TakeAsync(CancellationToken cancellationToken) =>
        await turn.WaitAsync(LongestWait, cancellationToken)
            ? new Turn(turn)
            : throw new RejectedException(RejectionKind.Unavailable, "file.busy");

    public void Dispose() => turn.Dispose();

    private sealed class Turn(SemaphoreSlim turn) : IDisposable
    {
        private int isEnded;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref isEnded, 1) == 0)
            {
                turn.Release();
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
