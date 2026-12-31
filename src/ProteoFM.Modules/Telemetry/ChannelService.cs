using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Telemetry;

/// <summary>Sets up the channels. Whoever plans work at the site of the meter may do it.</summary>
public sealed class ChannelService(
    ProteoDbContext context, OrganizationAccess access, ChannelReader reader, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private const string Taken = "channel.exists";

    /// <summary>Adds a channel to a meter. The first one counts for the meter, any other one is there to compare.</summary>
    public Task<ChannelDetails> CreateAsync(
        ActiveSession active, NewChannel request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        request.Check(clock.GetUtcNow());
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await HoldScopeAsync(active, token);
            var meter = await HoldMeterAsync(scope, request.MeterId, token);
            RequireUnits(meter, request.Quantity, request.Unit.Trim());
            if (request.Key is not null)
            {
                // Two people can record the same sensor at two machines. The second one waits and is refused.
                var sensor = $"sensor:{active.TenantId}:{request.SourceSystem?.Trim()}:{request.Key.Trim()}";
                await context.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({sensor}, 0))", token);
            }

            var now = clock.GetUtcNow();
            var channel = new Channel
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MeterId = meter.Id,
                Name = request.Name.Trim(),
                Quantity = request.Quantity,
                Unit = request.Unit.Trim(),
                Source = request.Source,
                SourceSystem = request.SourceSystem?.Trim(),
                Key = request.Key?.Trim(),
                ExpectedSeconds = request.ExpectedSeconds,
                IsSubmeter = request.IsSubmeter,
                InstalledAt = request.InstalledAt?.ToUniversalTime(),
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            context.Add(channel);
            if (await context.FindCountingAsync(meter.Id, token) is null)
            {
                Choose(active, channel, now, reason: null);
            }

            events.Audit("channel.created", Channel.Subject, channel.Id, active.UserId, new { meterId = meter.Id });
            idempotency.Complete(key, $"{collection}/{channel.Id}");
            await context.SaveOrRejectAsync(Taken, token);
            return await reader.DescribeAsync(scope, channel, token);
        }, cancellationToken);
    }

    public Task<ChannelDetails> ChangeAsync(
        ActiveSession active, Guid id, ChannelChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        return HoldAsync(active, id, change.Version, key, location, (channel, _) =>
        {
            change.Check(channel);
            if (change.IsActive && channel.RemovedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "channel.removed");
            }

            channel.Name = change.Name.Trim();
            channel.ExpectedSeconds = change.ExpectedSeconds;
            channel.IsSubmeter = change.IsSubmeter;
            channel.IsActive = change.IsActive;
            events.Audit("channel.changed", Channel.Subject, id, active.UserId, new { isActive = change.IsActive });
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// Ends the time of a sensor at a machine. Its samples stay with this channel, and the same key can go on at another
    /// machine from that moment (ADR-0087).
    /// </summary>
    public Task<ChannelDetails> RemoveAsync(
        ActiveSession active, Guid id, SensorRemoval request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Check(clock.GetUtcNow());
        return HoldAsync(active, id, request.Version, key, location, (channel, _) =>
        {
            if (channel.Source is ChannelSource.Manual)
            {
                throw new RejectedException(RejectionKind.Conflict, "channel.no_sensor");
            }

            if (channel.RemovedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "channel.removed");
            }

            if (request.RemovedAt <= channel.InstalledAt)
            {
                RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["removedAt"] = ["invalid"] });
            }

            channel.RemovedAt = request.RemovedAt.ToUniversalTime();
            channel.RemovedBy = active.UserId;
            channel.RemovalReason = request.Reason.Trim();
            channel.IsActive = false;
            events.Audit("channel.removed", Channel.Subject, id, active.UserId, new { removedAt = channel.RemovedAt });
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// Makes a channel the one that counts from now on. What the other one brought until now stays counted, and nothing is
    /// counted a second time (A25).
    /// </summary>
    public Task<ChannelDetails> CountAsync(
        ActiveSession active, Guid id, ChannelCount request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", request.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return HoldAsync(active, id, request.Version, key, location, async (channel, token) =>
        {
            if (!channel.IsActive)
            {
                throw new RejectedException(RejectionKind.Conflict, "channel.out_of_use");
            }

            var before = await context.FindCountingAsync(channel.MeterId, token);
            if (before == id)
            {
                throw new RejectedException(RejectionKind.Conflict, "channel.counts_already");
            }

            Choose(active, channel, clock.GetUtcNow(), request.Reason.Trim());
            events.Audit("channel.chosen", Channel.Subject, id, active.UserId, new { meterId = channel.MeterId, before });
        }, cancellationToken);
    }

    private Task<ChannelDetails> HoldAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<Channel, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await HoldScopeAsync(active, token);
            var found = await reader.FindAsync(scope, id, token);

            // The changes of all channels of a meter wait for each other.
            await HoldMeterAsync(scope, found.MeterId, token);
            var channel = await context.Channels.SingleAsync(row => row.Id == id, token);
            if (channel.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(channel, token);
            channel.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(scope, channel, token);
        }, cancellationToken);

    private async Task<AccessScope> HoldScopeAsync(ActiveSession active, CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(await context.HoldGrantsAsync(active, cancellationToken), Permission.ManageWorkOrders)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");

    private Task<Meter> HoldMeterAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        context.HoldAsync(reader.Meters(scope), id, version: null, cancellationToken);

    private void Choose(ActiveSession active, Channel channel, DateTimeOffset now, string? reason) =>
        context.Add(new ChannelChoice
        {
            Id = Guid.CreateVersion7(),
            TenantId = channel.TenantId,
            MeterId = channel.MeterId,
            ChannelId = channel.Id,
            ValidFrom = now,
            ChosenBy = active.UserId,
            Reason = reason,
        });

    /// <summary>
    /// Both units belong to the quantity. A counter adds up, and nothing can be added up in a unit whose zero is not nothing.
    /// </summary>
    private static void RequireUnits(Meter meter, Quantity quantity, string unit)
    {
        if (SampleUnits.Find(quantity, unit, meter.Unit) is null
            || (quantity is Quantity.Temperature && meter.Kind is MeterKind.Counter))
        {
            throw new RejectedException(RejectionKind.Mismatch, "channel.unit_mismatch")
            {
                Errors = new Dictionary<string, string[]> { ["unit"] = ["channel.unit_mismatch"] },
            };
        }
    }
}
