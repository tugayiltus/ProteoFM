using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Counts the connections that stay open, over everything that a person can follow live.</summary>
public sealed class LiveConnections
{
    /// <summary>Several windows and devices of one person, but no endless number of open connections.</summary>
    private const int Most = 8;

    private readonly ConcurrentDictionary<(Guid Tenant, Guid User), int> _open = new();

    /// <summary>Takes a place for one connection. The caller gives it back by disposing it.</summary>
    /// <param name="active">The person who connects.</param>
    /// <param name="refusal">The error code when all places are taken.</param>
    public IDisposable Enter(ActiveSession active, string refusal)
    {
        ArgumentNullException.ThrowIfNull(active);
        var person = (active.TenantId, active.UserId);
        if (_open.AddOrUpdate(person, 1, (_, count) => count + 1) > Most)
        {
            Leave(person);
            throw new RejectedException(RejectionKind.Conflict, refusal);
        }

        return new Place(() => Leave(person));
    }

    private void Leave((Guid Tenant, Guid User) person)
    {
        // Removes the entry only while the count is still the one that was seen.
        while (_open.TryGetValue(person, out var count))
        {
            if (count > 1 ? _open.TryUpdate(person, count - 1, count) : _open.TryRemove(new(person, count)))
            {
                return;
            }
        }
    }

    private sealed class Place(Action leave) : IDisposable
    {
        private int _isLeft;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _isLeft, 1) == 0)
            {
                leave();
            }
        }
    }
}

internal static class LiveSessions
{
    /// <summary>
    /// Whether the sign-in of an open connection still counts. The connection itself is no activity. Otherwise a window
    /// that nobody looks at would never sign out.
    /// </summary>
    public static Task<bool> IsSignedInAsync(
        this ProteoDbContext context, ActiveSession active, DateTimeOffset idleSince, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        context.Sessions.AnyAsync(
            row => row.Id == active.Id && row.ExpiresAt > now && row.LastSeenAt > idleSince, cancellationToken);
}
