using System.Diagnostics.CodeAnalysis;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>One record of a bulk action, in the version that the person has seen.</summary>
public sealed record BulkItem(Guid Id, int Version);

/// <summary>Gives several records to the same person or queue.</summary>
public sealed record BulkAssignment(IReadOnlyList<BulkItem> Items, Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId);

/// <summary>Cancels several records for the same reason.</summary>
public sealed record BulkCancellation(IReadOnlyList<BulkItem> Items, string Reason);

/// <param name="Id">The record.</param>
/// <param name="IsDone">True when the change of this record is saved.</param>
/// <param name="Code">Why the record was refused.</param>
public sealed record BulkResult(Guid Id, bool IsDone, string? Code);

/// <summary>Changes several work orders. Each record is checked and saved by itself.</summary>
public sealed class BulkService(
    ProteoDbContext context, OrganizationAccess access, AssignmentService assignments, WorkOrderService workOrders,
    IdempotencyGuard idempotency)
{
    private const int LargestCount = 50;
    private const string Replayed = "idempotency.replayed";

    public Task<IReadOnlyList<BulkResult>> AssignAsync(
        ActiveSession active, BulkAssignment change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        return RunAsync(active, change.Items, key, collection, (item, itemKey) => assignments.AssignAsync(
            active, item.Id, new AssignmentChange(item.Version, change.AssigneeId, change.TeamId, change.DepartmentId),
            itemKey, $"{collection}/{item.Id}", cancellationToken), cancellationToken);
    }

    public Task<IReadOnlyList<BulkResult>> CancelAsync(
        ActiveSession active, BulkCancellation cancellation, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cancellation);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", cancellation.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return RunAsync(active, cancellation.Items, key, collection, (item, itemKey) => workOrders.CancelAsync(
            active, item.Id, new WorkOrderCancellation(item.Version, cancellation.Reason),
            itemKey, $"{collection}/{item.Id}", cancellationToken), cancellationToken);
    }

    /// <summary>Refuses an empty list, one that is too long and one that names a record twice.</summary>
    internal static void RequireItems([NotNull] IReadOnlyList<BulkItem>? items)
    {
        if (items is null || items.Count is < 1 or > LargestCount
            || items.Any(item => item is null || item.Id == Guid.Empty)
            || items.DistinctBy(item => item.Id).Count() != items.Count)
        {
            throw new RejectedException(RejectionKind.Mismatch, "bulk.invalid_items");
        }
    }

    /// <summary>Changes each record in a transaction of its own and collects the refusals.</summary>
    internal async Task<IReadOnlyList<BulkResult>> RunAsync(
        ActiveSession active, IReadOnlyList<BulkItem>? items, WriteKey? key, string collection,
        Func<BulkItem, WriteKey?, Task> change, CancellationToken cancellationToken)
    {
        RequireItems(items);
        await StartAsync(active, key, collection, cancellationToken);
        var results = new List<BulkResult>(items.Count);
        foreach (var item in items)
        {
            // What a refused record left behind must not be saved together with the next one.
            context.ChangeTracker.Clear();
            var code = await RefusalOfAsync(
                () => change(item, key is null ? null : key with { Operation = $"{key.Operation}:{item.Id}" }));
            results.Add(new BulkResult(item.Id, code is null, code));
        }

        return results;
    }

    /// <summary>
    /// Refuses the key of another request. A repeat of the same request goes on: records that are done stay as they
    /// are, and records that an interruption left out are changed now.
    /// </summary>
    private async Task StartAsync(
        ActiveSession active, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        if (key is null)
        {
            return;
        }

        try
        {
            await access.ExecuteForMemberAsync(active, async (_, token) =>
            {
                await idempotency.EnterAsync(key, token);
                idempotency.Complete(key, collection);
                return await context.SaveChangesAsync(token);
            }, cancellationToken);
        }
        catch (RejectedException error) when (error.Code == Replayed)
        {
            // The records have keys of their own.
        }
    }

    /// <summary>The code of the refusal, or null when the record is done, now or by the first request.</summary>
    private static async Task<string?> RefusalOfAsync(Func<Task> change)
    {
        try
        {
            await change();
            return null;
        }
        catch (RejectedException error)
        {
            return error.Code == Replayed ? null : error.Code;
        }
    }
}
