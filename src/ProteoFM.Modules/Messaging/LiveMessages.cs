using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Messaging;

public enum LiveSignalKind
{
    /// <summary>Where a conversation stands now. The client asks for the messages that it does not have yet.</summary>
    Position,

    /// <summary>The person takes no part in this conversation any more. The client forgets what it shows of it.</summary>
    Closed,

    /// <summary>Nothing new. It keeps the connection open and shows that it still works.</summary>
    Alive,

    /// <summary>The session or the membership is over. The client does not connect again.</summary>
    Ended,
}

/// <summary>One sign on a live connection. It never carries text, so there is nothing to take back (ADR-0062).</summary>
public sealed record LiveSignal(
    LiveSignalKind Kind, Guid? ConversationId = null, long? LastSequence = null, long? ReadSequence = null);

/// <summary>
/// Keeps the live connections. Each one looks at the database again and again as if it were a new request, so it sees the
/// end of a session, a membership or a department by itself, whichever process has caused it.
/// </summary>
public sealed class LiveMessages(IServiceScopeFactory scopes, IOptions<SessionOptions> limits, TimeProvider clock)
{
    /// <summary>The longest time between a change and its signal.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>Several windows and devices of one person, but no endless number of open connections.</summary>
    internal const int MostConnections = 8;

    private const int LooksPerSign = 10;
    private readonly ConcurrentDictionary<(Guid Tenant, Guid User), int> _open = new();

    /// <summary>Takes a place for one connection. The caller gives it back by disposing it.</summary>
    public IDisposable Enter(ActiveSession active)
    {
        ArgumentNullException.ThrowIfNull(active);
        var person = (active.TenantId, active.UserId);
        if (_open.AddOrUpdate(person, 1, (_, count) => count + 1) > MostConnections)
        {
            Leave(person);
            throw new RejectedException(RejectionKind.Conflict, "message.too_many_connections");
        }

        return new Place(() => Leave(person));
    }

    /// <summary>
    /// Refuses somebody who may not use messages, before the answer starts. Afterwards there is no status code to tell it.
    /// </summary>
    public async Task RequireAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        await scope.ServiceProvider.GetRequiredService<OrganizationAccess>().ExecuteForMemberAsync(
            active, (_, token) => context.RequireMessagingAsync(active.UserId, token), cancellationToken);
    }

    /// <summary>
    /// Begins with the position of every conversation, so a client that was away learns at once where it has gaps. Then come
    /// only the changes. The end of the token is the usual end.
    /// </summary>
    public async IAsyncEnumerable<LiveSignal> FollowAsync(
        ActiveSession active, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var known = new Dictionary<Guid, Position>();
        for (var look = 0; ; look++)
        {
            var isSign = look % LooksPerSign == 0;
            var (isOver, present) = await LookAsync(active, isSign, cancellationToken);
            if (isOver)
            {
                yield break;
            }

            if (present is null)
            {
                yield return new LiveSignal(LiveSignalKind.Ended);
                yield break;
            }

            foreach (var gone in known.Keys.Except(present.Select(row => row.Id)).ToList())
            {
                known.Remove(gone);
                yield return new LiveSignal(LiveSignalKind.Closed, gone);
            }

            foreach (var row in present.Where(row => known.GetValueOrDefault(row.Id) != row).ToList())
            {
                known[row.Id] = row;
                yield return new LiveSignal(LiveSignalKind.Position, row.Id, row.LastSequence, row.ReadSequence);
            }

            if (isSign)
            {
                yield return new LiveSignal(LiveSignalKind.Alive);
            }

            if (!await WaitAsync(cancellationToken))
            {
                yield break;
            }
        }
    }

    /// <returns>False when the connection is over.</returns>
    private static async Task<bool> WaitAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Interval, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        return !cancellationToken.IsCancellationRequested;
    }

    /// <returns>No positions when the session has ended or the person may not use messages any more.</returns>
    private async Task<(bool IsOver, List<Position>? Present)> LookAsync(
        ActiveSession active, bool isSign, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
            return (false, await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
                new TenantScope(active.TenantId, active.UserId),
                token => ReadAsync(context, active, isSign, token), cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The browser has closed the connection, or the server stops. There is nobody to tell.
            return (true, null);
        }
    }

    private async Task<List<Position>?> ReadAsync(
        ProteoDbContext context, ActiveSession active, bool isSign, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var idleSince = now - limits.Value.Idle;

        // An open connection is no activity. Otherwise a window that nobody looks at would never sign out.
        if (!await context.Sessions.AnyAsync(
                row => row.Id == active.Id && row.ExpiresAt > now && row.LastSeenAt > idleSince, cancellationToken)
            || !await context.MessagingMembers().AnyAsync(member => member.UserId == active.UserId, cancellationToken))
        {
            return null;
        }

        if (isSign)
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO org.presences (tenant_id, user_id, last_seen_at)
                VALUES ({active.TenantId}, {active.UserId}, {now})
                ON CONFLICT (tenant_id, user_id) DO UPDATE SET last_seen_at = excluded.last_seen_at
                """, cancellationToken);
        }

        return await context.ConversationsOf(active.UserId).OrderBy(row => row.Id)
            .Select(row => new Position(
                row.Id, row.LastSequence,
                context.ConversationReceipts
                    .Where(receipt => receipt.ConversationId == row.Id && receipt.UserId == active.UserId)
                    .Select(receipt => (long?)receipt.ReadSequence).SingleOrDefault() ?? 0))
            .ToListAsync(cancellationToken);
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

    private sealed record Position(Guid Id, long LastSequence, long ReadSequence);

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
