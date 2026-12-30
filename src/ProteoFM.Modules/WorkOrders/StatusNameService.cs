using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Status">The state that everything else goes by.</param>
/// <param name="Names">The own name by language. A language that is missing shows the name of the app.</param>
public sealed record StatusNames(WorkOrderStatus Status, IReadOnlyDictionary<string, string> Names);

/// <param name="Names">Replaces all own names of the state. Nothing in it brings back the names of the app.</param>
public sealed record StatusNamesChange(IReadOnlyDictionary<string, string> Names);

/// <summary>The own names of states. Every member reads them, and an administrator changes them.</summary>
public sealed class StatusNameService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events)
{
    /// <summary>A name stands in a badge.</summary>
    internal const int LongestName = 40;

    public Task<IReadOnlyList<StatusNames>> ListAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync<IReadOnlyList<StatusNames>>(active, async (_, token) =>
            await context.ReadStatusNamesAsync(token), cancellationToken);

    public Task<StatusNames> SetAsync(
        ActiveSession active, WorkOrderStatus status, StatusNamesChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var names = change.Names ?? throw FieldChecks.NotSupported("names");
        if (!Enum.IsDefined(status))
        {
            throw new RejectedException(RejectionKind.NotFound, "not_found");
        }

        var errors = new Dictionary<string, string[]>();
        foreach (var (language, name) in names)
        {
            errors.CheckText($"names.{language}", name, LongestName);
            errors.CheckOptionalLanguage($"names.{language}", language);
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageOrgSettings, token);
            await context.StatusNames.Where(row => row.Status == status).ExecuteDeleteAsync(token);
            List<StatusName> rows =
            [
                .. names.Select(name => new StatusName
                {
                    TenantId = active.TenantId,
                    Status = status,
                    Language = name.Key,
                    Name = name.Value.Trim(),
                }),
            ];
            context.AddRange(rows);
            events.Audit("status_name.changed", "organization", active.TenantId, active.UserId, new { status = $"{status}" });
            idempotency.Complete(key, collection);

            // Two states with one name could not be told apart.
            await context.SaveOrRejectAsync("status_name.taken", token);
            return StatusNameReads.Describe(status, rows);
        }, cancellationToken);
    }
}

internal static class StatusNameReads
{
    /// <summary>The own names of each state that has one.</summary>
    public static async Task<List<StatusNames>> ReadStatusNamesAsync(
        this ProteoDbContext context, CancellationToken cancellationToken) =>
        [.. (await context.StatusNames.AsNoTracking().ToListAsync(cancellationToken)).GroupBy(row => row.Status)
            .OrderBy(rows => rows.Key).Select(rows => Describe(rows.Key, rows))];

    public static StatusNames Describe(WorkOrderStatus status, IEnumerable<StatusName> rows) =>
        new(status, new SortedDictionary<string, string>(
            rows.ToDictionary(row => row.Language, row => row.Name), StringComparer.Ordinal));
}
