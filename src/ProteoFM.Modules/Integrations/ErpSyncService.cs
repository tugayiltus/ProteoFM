using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <param name="Applied">New entries that changed something here.</param>
/// <param name="Repeated">Entries that came before, so nothing happened.</param>
/// <param name="OutOfOrder">Entries that came after a newer version.</param>
/// <param name="Failed">Entries that wait in the queue of errors now.</param>
/// <param name="Skipped">Records that the connection may not send, by its scopes or its sites.</param>
public sealed record SyncResult(int Applied, int Repeated, int OutOfOrder, int Failed, int Skipped);

/// <summary>
/// Fetches the records of an outside system. Each one goes through the inbox in a transaction of its own, so a run that
/// breaks in the middle keeps what it has, and the next run repeats nothing.
/// </summary>
public sealed partial class ErpSyncService(
    ProteoDbContext context, OrganizationAccess access, IErpAdapter adapter, InboxProcessor processor, InboxComparer comparer,
    IOptions<IntegrationOptions> options, TimeProvider clock, ILogger<ErpSyncService> logger)
{
    private static readonly TimeSpan BrokenWait = TimeSpan.FromMinutes(5);

    public async Task<SyncResult> RunAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        var first = await WithConnectorAsync(active, id, (connector, _) => Task.FromResult(connector), cancellationToken);
        var result = new SyncResult(0, 0, 0, 0, 0);
        await foreach (var input in FetchAsync(first.SourceSystem, cancellationToken))
        {
            // The connection is read again for each record: it can be closed or lose a right during the run.
            var ended = await WithConnectorAsync(active, id, async (connector, token) =>
            {
                if (!MaySend(connector, input))
                {
                    return null;
                }

                var (entry, isRepeated) = await processor.ReceiveAsync(
                    connector, input, options.Value.MostFailedEvents, BrokenWait, token);
                return new Ended(entry.State, isRepeated);
            }, cancellationToken);
            result = ended switch
            {
                null => result with { Skipped = result.Skipped + 1 },
                { IsRepeated: true } => result with { Repeated = result.Repeated + 1 },
                { State: InboxState.Applied } => result with { Applied = result.Applied + 1 },
                { State: InboxState.OutOfOrder } => result with { OutOfOrder = result.OutOfOrder + 1 },
                _ => result with { Failed = result.Failed + 1 },
            };
        }

        return result;
    }

    /// <summary>Names what differs between the system and the entries here. It changes nothing.</summary>
    public async Task<InboxDifferences> CompareAsync(
        ActiveSession active, Guid id, InboxKind kind, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var first = await WithConnectorAsync(active, id, (connector, _) => Task.FromResult(connector), cancellationToken);
        var newest = new Dictionary<string, long>(StringComparer.Ordinal);
        await foreach (var input in FetchAsync(first.SourceSystem, cancellationToken))
        {
            if (input.Kind == kind && MaySend(first, input))
            {
                newest[input.Key] = Math.Max(newest.GetValueOrDefault(input.Key), input.Version);
            }
        }

        var records = newest.Select(record => new ComparedRecord(record.Key, record.Value)).ToList();
        return await WithConnectorAsync(
            active, id, (connector, token) => comparer.CompareAsync(connector, new InboxComparison(kind, records, since), token),
            cancellationToken);
    }

    private sealed record Ended(InboxState State, bool IsRepeated);

    private static bool MaySend(Connector connector, NewInboxEvent input) =>
        connector.Has(input.Scope) && connector.FacilityIds.Contains(input.FacilityId);

    private Task<T> WithConnectorAsync<T>(
        ActiveSession active, Guid id, Func<Connector, CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            context.ChangeTracker.Clear();
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            var connector = await context.FindConnectorAsync(id, token);
            connector.RequireOpen(clock.GetUtcNow());
            return adapter.IsReady
                ? await work(connector, token)
                : throw new RejectedException(RejectionKind.Conflict, "integration.no_adapter");
        }, cancellationToken);

    /// <summary>One record after the other, with one answer for whatever goes wrong on the other side.</summary>
    private async IAsyncEnumerable<NewInboxEvent> FetchAsync(
        string sourceSystem, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var records = adapter.ReadAsync(sourceSystem, cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (await NextAsync(records, sourceSystem) is { } record)
        {
            yield return record;
        }
    }

    private async Task<NewInboxEvent?> NextAsync(IAsyncEnumerator<NewInboxEvent> records, string sourceSystem)
    {
        try
        {
            if (!await records.MoveNextAsync())
            {
                return null;
            }

            records.Current.Check();
            return records.Current;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or RejectedException)
        {
            LogBroken(logger, sourceSystem, error.GetType().Name);
            throw new RejectedException(RejectionKind.Unavailable, "integration.source_failed") { RetryAfter = BrokenWait };
        }
    }

    [LoggerMessage(LogLevel.Warning, "The records of the outside system {SourceSystem} could not be read: {Error}")]
    private static partial void LogBroken(ILogger logger, string sourceSystem, string error);
}
