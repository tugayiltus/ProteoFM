using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

/// <summary>What became of an entry.</summary>
/// <param name="Id">The entry here.</param>
/// <param name="State">Whether it was applied, came too late or waits in the queue of errors.</param>
/// <param name="IsRepeated">The same entry came before. It had no second effect.</param>
/// <param name="Error">Why it was not applied.</param>
/// <param name="ErrorFields">The fields that did not fit.</param>
/// <param name="PurchaseOrderId">The order that it made or changed.</param>
public sealed record InboxAnswer(
    Guid Id, InboxState State, bool IsRepeated, string? Error, IReadOnlyList<string> ErrorFields, Guid? PurchaseOrderId);

/// <summary>What the outside system believes to have sent.</summary>
/// <param name="Kind">The kind of the entries.</param>
/// <param name="Items">Up to 500 records, each with its newest version.</param>
/// <param name="Since">Entries that came later and that the list does not name are reported too.</param>
public sealed record InboxComparison(
    [property: JsonRequired] InboxKind Kind, [property: JsonRequired] IReadOnlyList<ComparedRecord> Items,
    DateTimeOffset? Since = null);

public sealed record ComparedRecord([property: JsonRequired] string Key, [property: JsonRequired] long Version);

/// <summary>For an outside system: brings entries and asks which of them arrived.</summary>
public sealed class InboxService(
    IntegrationAccess access, InboxProcessor processor, InboxComparer comparer, IOptions<IntegrationOptions> options)
{
    private static readonly TimeSpan BusyWait = TimeSpan.FromMinutes(5);

    public Task<InboxAnswer> ReceiveAsync(string? key, NewInboxEvent input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        return access.WriteAsync(key, input.Scope, async (connector, token) =>
        {
            input.Check();
            if (!connector.FacilityIds.Contains(input.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "integration.scope_missing");
            }

            var (entry, isRepeated) = await processor.ReceiveAsync(
                connector, input, options.Value.MostFailedEvents, BusyWait, token);
            return new InboxAnswer(
                entry.Id, entry.State, isRepeated, entry.LastError, entry.ErrorFields, entry.PurchaseOrderId);
        }, cancellationToken);
    }

    /// <summary>Names every difference between what the system sent and what is here. It changes nothing.</summary>
    public Task<InboxDifferences> CompareAsync(string? key, InboxComparison input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Items is { Count: > InboxComparer.MostRecords })
        {
            throw FieldChecks.NotSupported("items");
        }

        return access.ReadAsync(key, NewInboxEvent.ScopeOf(input.Kind), (connector, token) =>
            comparer.CompareAsync(connector, input, token), cancellationToken);
    }
}
