using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.Modules.Machines;

/// <summary>
/// For an outside system: brings the events of its machines. The answer says only what became of each message. It holds
/// nothing that a machine could carry out (ADR-0083).
/// </summary>
public sealed class MachineEventService(
    ProteoDbContext context, IntegrationAccess access, MachineSettlement settlement, IOptions<TelemetryOptions> options,
    TimeProvider clock)
{
    /// <summary>
    /// Keeps the good messages of a batch one after the other and names the reason for every other one. Batches of one
    /// organization wait for each other, so the same alarm in two of them opens one thing.
    /// </summary>
    public Task<MachineEventAnswer> ReceiveAsync(
        string? key, NewMachineEvents request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return access.WriteAsync(key, IntegrationScope.SendMachineEvents, async (connector, token) =>
        {
            request.Check();
            var results = new List<MachineEventResult>(request.Events.Count);
            foreach (var (index, row) in request.Events.Index())
            {
                results.Add(await ReceiveAsync(connector, index, row, token));
            }

            return new MachineEventAnswer(
                CountOf(results, MachineEventOutcome.Stored), CountOf(results, MachineEventOutcome.Repeated),
                CountOf(results, MachineEventOutcome.Conflict), CountOf(results, MachineEventOutcome.Refused), results);
        }, cancellationToken);
    }

    private static int CountOf(List<MachineEventResult> results, MachineEventOutcome outcome) =>
        results.Count(row => row.Outcome == outcome);

    private async Task<MachineEventResult> ReceiveAsync(
        Connector connector, int index, NewMachineEvent sent, CancellationToken cancellationToken)
    {
        MachineEventResult Refuse(MachineEventRefusal reason) =>
            new(index, sent.MessageId, MachineEventOutcome.Refused, reason, Review: null);

        if (!sent.IsReadable)
        {
            return Refuse(MachineEventRefusal.WrongField);
        }

        var row = sent.Trimmed();

        // A machine at another site gets the same answer as one that is not there.
        var device = await context.MachineDevices.AsNoTracking().SingleOrDefaultAsync(
            device => device.SourceSystem == connector.SourceSystem && device.Key == row.Device && device.IsActive
                && context.Assets.Any(asset => asset.Id == device.AssetId
                    && connector.FacilityIds.Contains(asset.FacilityId)), cancellationToken);
        if (device is null)
        {
            return Refuse(MachineEventRefusal.UnknownDevice);
        }

        var occurredAt = DatabaseClock.ToStored(row.OccurredAt);
        if (await FindSameAsync(connector, row, occurredAt, cancellationToken) is { } outcome)
        {
            return new(index, row.MessageId, outcome, Reason: null, Review: null);
        }

        var now = clock.GetUtcNow();
        if (occurredAt > now)
        {
            return Refuse(MachineEventRefusal.Future);
        }

        if (occurredAt < now.AddDays(-options.Value.OldestSampleDays))
        {
            return Refuse(MachineEventRefusal.TooOld);
        }

        var code = await context.MachineCodes.SingleOrDefaultAsync(
            code => code.SourceSystem == connector.SourceSystem && code.Code == row.Code, cancellationToken)
            ?? AddUnknown(connector, row.Code, now);
        var message = new MachineEvent
        {
            Id = Guid.CreateVersion7(),
            TenantId = connector.TenantId,
            SourceSystem = connector.SourceSystem,
            MessageId = row.MessageId,
            DeviceId = device.Id,
            CodeId = code.Id,
            Kind = row.Kind,
            State = row.State,
            OccurredAt = occurredAt,
            ReceivedAt = now,
            ConnectorId = connector.Id,
        };
        message.Review = await settlement.SettleAsync(message, device, code, cancellationToken);
        context.Add(message);

        // The next message of the batch has to find what this one changed.
        await context.SaveChangesAsync(cancellationToken);
        return new(index, row.MessageId, MachineEventOutcome.Stored, Reason: null, message.Review);
    }

    /// <returns>Null when no message has this id.</returns>
    private async Task<MachineEventOutcome?> FindSameAsync(
        Connector connector, NewMachineEvent row, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        var known = await context.MachineEvents.AsNoTracking()
            .Where(message => message.SourceSystem == connector.SourceSystem && message.MessageId == row.MessageId)
            .Select(message => new
            {
                // The key can name another machine by now. The message is still the same.
                Device = context.MachineDevices.Where(device => device.Id == message.DeviceId)
                    .Select(device => device.Key).Single(),
                message.Kind,
                message.State,
                message.OccurredAt,
                Code = context.MachineCodes.Where(code => code.Id == message.CodeId).Select(code => code.Code).Single(),
            }).SingleOrDefaultAsync(cancellationToken);
        return known is null ? null
            : known.Device == row.Device && known.Kind == row.Kind && known.State == row.State
                && known.OccurredAt == occurredAt && known.Code == row.Code
                ? MachineEventOutcome.Repeated
                : MachineEventOutcome.Conflict;
    }

    /// <summary>Nobody knows the code yet. It gets its place in the list, where a planner can name it.</summary>
    private MachineCode AddUnknown(Connector connector, string code, DateTimeOffset now)
    {
        var added = new MachineCode
        {
            Id = Guid.CreateVersion7(),
            TenantId = connector.TenantId,
            SourceSystem = connector.SourceSystem,
            Code = code,
            CreatedAt = now,
        };
        context.Add(added);
        return added;
    }
}
