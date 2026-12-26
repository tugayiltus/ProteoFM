using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Mail;

namespace ProteoFM.Modules.Platform;

/// <summary>
/// Handles one type of event. Changes to the database happen exactly once. Anything outside it, such as a
/// sent message, can repeat when a worker stops between the effect and the commit.
/// </summary>
public interface IOutboxConsumer
{
    /// <summary>Stays the same forever: it marks which events this consumer has already handled.</summary>
    string Name { get; }

    string EventType { get; }

    /// <summary>Runs inside a tenant session of the event's organization.</summary>
    Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);
}

/// <summary>What an operator watches: a growing age or delay means that the workers do not keep up.</summary>
/// <param name="Waiting">Events that are not delivered yet and have attempts left.</param>
/// <param name="OldestAge">The time since the oldest of them happened.</param>
/// <param name="Lag">How long the most overdue of them has been due.</param>
/// <param name="DeadLetters">Events without attempts left, which includes mail that could not be sent.</param>
public sealed record OutboxStatus(int Waiting, TimeSpan OldestAge, TimeSpan Lag, int DeadLetters);

/// <summary>Leases events and hands them to their consumers. Any number of workers can run at once.</summary>
public sealed partial class OutboxProcessor(
    IServiceScopeFactory scopes, TimeProvider clock, IOptions<OutboundOptions> outbound,
    ILogger<OutboxProcessor> logger)
{
    public const int MaxAttempts = 8;
    private const int BatchSize = 10;
    private const int MaxJitterPercent = 20;
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongestDelay = TimeSpan.FromHours(1);

    // These types stay where they are, with all their attempts.
    private readonly string[] held = outbound.Value.Paused ? [.. OutboundEvents.Types] : [];

    /// <returns>The number of leased events. Zero means that nothing is due.</returns>
    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        var messages = await LeaseAsync(cancellationToken);
        foreach (var message in messages)
        {
            // Another worker can already own an event whose lease ran out while this batch was busy.
            if (clock.GetUtcNow() < message.LeasedUntil)
            {
                await ProcessAsync(message, cancellationToken);
            }
        }

        return messages.Count;
    }

    /// <summary>Counts over all organizations, so it names none of them.</summary>
    public async Task<OutboxStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        var events = context.Outbox.IgnoreQueryFilters();
        var open = events.Where(row => row.ProcessedAt == null && row.DeadLetteredAt == null);
        var waiting = await open.GroupBy(_ => 1)
            .Select(rows => new
            {
                Count = rows.Count(),
                Oldest = rows.Min(row => row.OccurredAt),
                Due = rows.Min(row => row.AvailableAt),
            })
            .SingleOrDefaultAsync(cancellationToken);
        var deadLetters = await events.CountAsync(row => row.DeadLetteredAt != null, cancellationToken);
        return waiting is null
            ? new OutboxStatus(0, TimeSpan.Zero, TimeSpan.Zero, deadLetters)
            : new OutboxStatus(waiting.Count, Since(waiting.Oldest), Since(waiting.Due), deadLetters);

        TimeSpan Since(DateTimeOffset time) => now > time ? now - time : TimeSpan.Zero;
    }

    private static TimeSpan GetDelay(int attempts)
    {
        var delay = FirstDelay * Math.Pow(2, attempts - 1);
        var jitter = 1 + (RandomNumberGenerator.GetInt32(MaxJitterPercent + 1) / 100.0);
        return (delay < LongestDelay ? delay : LongestDelay) * jitter;
    }

    private async Task<List<OutboxMessage>> LeaseAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        var leaseId = Guid.CreateVersion7();
        var leasedUntil = now + LeaseDuration;

        // The attempt counts from the lease on, so an event that crashes the process also runs out of attempts.
        return await context.Outbox.FromSql(
            $"""
            UPDATE platform.outbox SET lease_id = {leaseId}, leased_until = {leasedUntil}, attempts = attempts + 1
            WHERE id IN (
                SELECT id FROM platform.outbox
                WHERE processed_at IS NULL AND dead_lettered_at IS NULL AND available_at <= {now}
                    AND (leased_until IS NULL OR leased_until <= {now})
                    AND type <> ALL ({held})
                ORDER BY available_at, id LIMIT {BatchSize} FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).IgnoreQueryFilters().AsNoTracking().ToListAsync(cancellationToken);
    }

    private async Task ProcessAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        using var activity = new Activity("outbox.process");
        if (message.CorrelationId is { } correlationId)
        {
            activity.SetParentId(
                ActivityTraceId.CreateFromString(correlationId), ActivitySpanId.CreateRandom());
        }

        activity.Start();
        try
        {
            if (message.Attempts > MaxAttempts)
            {
                throw new TimeoutException("Every earlier attempt stopped without a result.");
            }

            foreach (var consumer in GetConsumerNames(message.Type))
            {
                await DeliverAsync(message, consumer, cancellationToken);
            }

            await SaveResultAsync(message, clock.GetUtcNow(), null, null, message.AvailableAt, cancellationToken);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            // The message of an exception can hold personal data. Its type and stack trace do not.
            var name = error.GetType().Name;
            var now = clock.GetUtcNow();
            var isDead = message.Attempts >= MaxAttempts;
            LogFailure(logger, isDead ? LogLevel.Error : LogLevel.Warning, message.Id, message.Type, message.Attempts,
                isDead, name, error.StackTrace);
            await SaveResultAsync(
                message, null, isDead ? now : null, name, now + GetDelay(message.Attempts), cancellationToken);
        }
    }

    private List<string> GetConsumerNames(string eventType)
    {
        using var scope = scopes.CreateScope();
        var names = scope.ServiceProvider.GetServices<IOutboxConsumer>()
            .Where(consumer => consumer.EventType == eventType).Select(consumer => consumer.Name).ToList();

        // An event that nobody handles is a mistake. Marking it processed would hide it.
        return names.Count > 0 ? names : throw new InvalidOperationException($"No consumer for '{eventType}'.");
    }

    private async Task DeliverAsync(OutboxMessage message, string consumerName, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var consumer = scope.ServiceProvider.GetServices<IOutboxConsumer>()
            .Single(candidate => candidate.EventType == message.Type && candidate.Name == consumerName);
        await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(message.TenantId, null), async token =>
            {
                if (await context.OutboxDeliveries.AnyAsync(
                    row => row.MessageId == message.Id && row.Consumer == consumerName, token))
                {
                    return false;
                }

                // Saved before the work: a second worker with the same event waits here, and then fails.
                context.Add(new OutboxDelivery
                {
                    TenantId = message.TenantId,
                    MessageId = message.Id,
                    Consumer = consumerName,
                    DeliveredAt = clock.GetUtcNow(),
                });
                await context.SaveChangesAsync(token);
                await consumer.HandleAsync(message, token);
                await context.SaveChangesAsync(token);
                return true;
            }, cancellationToken);
    }

    /// <summary>Changes nothing when another worker has taken the event over.</summary>
    private async Task SaveResultAsync(
        OutboxMessage message, DateTimeOffset? processedAt, DateTimeOffset? deadLetteredAt, string? error,
        DateTimeOffset availableAt, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        await scope.ServiceProvider.GetRequiredService<ITenantSession>().ExecuteAsync(
            new TenantScope(message.TenantId, null),
            token => context.Outbox.Where(row => row.Id == message.Id && row.LeaseId == message.LeaseId)
                .ExecuteUpdateAsync(
                    row => row.SetProperty(item => item.ProcessedAt, processedAt)
                        .SetProperty(item => item.DeadLetteredAt, deadLetteredAt)
                        .SetProperty(item => item.LastError, error)
                        .SetProperty(item => item.AvailableAt, availableAt)
                        .SetProperty(item => item.LeaseId, (Guid?)null)
                        .SetProperty(item => item.LeasedUntil, (DateTimeOffset?)null),
                    token),
            cancellationToken);
    }

    [LoggerMessage(Message = "Event {MessageId} of type {EventType} failed at attempt {Attempt}. "
        + "Dead letter: {IsDead}. {ErrorType}\n{ErrorStack}")]
    private static partial void LogFailure(
        ILogger logger, LogLevel level, Guid messageId, string eventType, int attempt, bool isDead,
        string errorType, string? errorStack);
}
