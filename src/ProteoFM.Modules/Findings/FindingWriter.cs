using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Findings;

/// <summary>Runs every change of a finding: one after the other, and only from the version that the person saw.</summary>
public sealed class FindingWriter(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, FindingReader reader)
{
    /// <param name="hold">What has to be held before the finding, for a change that touches more than it.</param>
    /// <param name="version">Null for a step that gives the same result to everybody, whoever comes first.</param>
    internal Task<FindingDetails> ChangeAsync(
        ActiveSession active, Guid id, int? version, WriteKey? key, string location,
        Func<Finding, IReadOnlyCollection<AccessGrant>, CancellationToken, Task> change, CancellationToken cancellationToken,
        Func<CancellationToken, Task>? hold = null)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            if (hold is not null)
            {
                await hold(token);
            }

            await context.LockFindingAsync(id, token);
            var row = await reader.FindAsync(grants, active.UserId, id, token);
            if (version is { } seen && row.Version != seen)
            {
                throw FindingRefusals.Outdated();
            }

            await change(row, grants, token);
            if (context.Entry(row).State == EntityState.Modified)
            {
                row.Version++;
            }

            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }
}
