using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.LocationSharing;

public enum SharingSignalKind
{
    /// <summary>Something is new at the site. The client reads it again, and that counts as a look.</summary>
    Changed,

    /// <summary>Nothing new. It keeps the connection open and shows that it still works.</summary>
    Alive,

    /// <summary>The sign-in or the right is over. The client forgets the positions and does not connect again.</summary>
    Ended,
}

/// <summary>One sign on a live connection. It carries no position and names nobody (ADR-0074).</summary>
public sealed record SharingSignal(SharingSignalKind Kind);

/// <summary>
/// Tells an open map when to read again. Each look at the database checks the sign-in and the right anew, so a right that
/// was taken away ends the connection by itself.
/// </summary>
public sealed class LiveSharing(IServiceScopeFactory scopes, IOptions<SessionOptions> limits, TimeProvider clock)
{
    /// <summary>The longest time between a change and its signal.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    private const int LooksPerSign = 10;

    /// <summary>
    /// Refuses somebody who may not see the site, before the answer starts. Afterwards there is no status code to tell it.
    /// </summary>
    public async Task RequireAsync(ActiveSession active, Guid facilityId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SharingBoard>()
            .ReadMarksAsync(active, facilityId, cancellationToken);
    }

    public async IAsyncEnumerable<SharingSignal> FollowAsync(
        ActiveSession active, Guid facilityId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IReadOnlyList<LiveMark>? known = null;
        for (var look = 0; ; look++)
        {
            var (isOver, present) = await LookAsync(active, facilityId, cancellationToken);
            if (isOver)
            {
                yield break;
            }

            if (present is null)
            {
                yield return new SharingSignal(SharingSignalKind.Ended);
                yield break;
            }

            if (known is null || !known.SequenceEqual(present))
            {
                known = present;
                yield return new SharingSignal(SharingSignalKind.Changed);
            }

            if (look % LooksPerSign == 0)
            {
                yield return new SharingSignal(SharingSignalKind.Alive);
            }

            await Task.Delay(Interval, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (cancellationToken.IsCancellationRequested)
            {
                yield break;
            }
        }
    }

    /// <returns>No marks when the sign-in has ended or the person may not see the site any more.</returns>
    private async Task<(bool IsOver, IReadOnlyList<LiveMark>? Present)> LookAsync(
        ActiveSession active, Guid facilityId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
            var now = clock.GetUtcNow();
            var isSignedIn = await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
                new TenantScope(active.TenantId, active.UserId),
                token => context.IsSignedInAsync(active, now - limits.Value.Idle, now, token), cancellationToken);
            return (false, isSignedIn
                ? await scope.ServiceProvider.GetRequiredService<SharingBoard>()
                    .ReadMarksAsync(active, facilityId, cancellationToken)
                : null);
        }
        catch (RejectedException)
        {
            // The right or the membership is gone. The signal that follows tells the client.
            return (false, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The browser has closed the connection, or the server stops. There is nobody to tell.
            return (true, null);
        }
    }
}
