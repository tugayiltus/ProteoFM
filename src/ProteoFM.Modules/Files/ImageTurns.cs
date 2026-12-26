using System.Collections.Concurrent;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// The image service takes one image at a time. An organization holds or waits for one of them at most, so nobody can
/// fill the queue for the others. It counts within one API process, which is what an installation has.
/// </summary>
public sealed class ImageTurns
{
    private readonly ConcurrentDictionary<Guid, byte> organizations = new();

    /// <returns>Ends the turn.</returns>
    /// <exception cref="RejectedException">An image of the organization is on its way.</exception>
    public IDisposable Take(Guid tenantId) =>
        organizations.TryAdd(tenantId, 0)
            ? new Turn(this, tenantId)
            : throw new RejectedException(RejectionKind.Unavailable, "file.busy");

    private sealed class Turn(ImageTurns turns, Guid tenantId) : IDisposable
    {
        private int isEnded;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref isEnded, 1) == 0)
            {
                turns.organizations.TryRemove(tenantId, out _);
            }
        }
    }
}
