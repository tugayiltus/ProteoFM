using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <summary>Counts the requests of each key in the current minute. The count lives in this process only.</summary>
public sealed class IntegrationLimits(IOptions<IntegrationOptions> options, TimeProvider clock)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly ConcurrentDictionary<Guid, Count> counts = new();

    internal void Enter(Guid connectorId)
    {
        var now = clock.GetUtcNow();
        var minute = new DateTimeOffset(now.Ticks - (now.Ticks % Window.Ticks), TimeSpan.Zero);
        var count = counts.AddOrUpdate(
            connectorId, _ => new Count(minute, 1),
            (_, last) => last.Minute == minute ? last with { Requests = last.Requests + 1 } : new Count(minute, 1));
        if (count.Requests > options.Value.RequestsPerMinute)
        {
            throw new RejectedException(RejectionKind.TooFast, "integration.limit") { RetryAfter = minute + Window - now };
        }
    }

    private sealed record Count(DateTimeOffset Minute, int Requests);
}
