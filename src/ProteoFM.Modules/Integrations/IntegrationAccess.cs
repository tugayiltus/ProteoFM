using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Integrations;

/// <summary>What an outside system learns about its own key.</summary>
/// <param name="Name">What the organization calls the connection.</param>
/// <param name="SourceSystem">The name under which everything is kept that it sends.</param>
/// <param name="Scopes">What the key can do.</param>
/// <param name="FacilityIds">The sites where it can do that.</param>
/// <param name="ValidUntil">The end of the key.</param>
public sealed record OwnConnection(
    string Name, string SourceSystem, IReadOnlyList<IntegrationScope> Scopes, IReadOnlyList<Guid> FacilityIds,
    DateTimeOffset ValidUntil);

/// <summary>
/// Runs work for an outside system after checking its key in the same transaction. Every request checks the key again, so a
/// key that was taken back opens no further page.
/// </summary>
public sealed class IntegrationAccess(
    ProteoDbContext context, ITenantSession session, IntegrationLimits limits, TrialGate trial, TimeProvider clock)
{
    internal const string KeyStart = "pfm_";

    public Task<OwnConnection> DescribeAsync(string? key, CancellationToken cancellationToken) =>
        ExecuteAsync(
            key, scope: null, writes: false,
            (row, _) => Task.FromResult(new OwnConnection(
                row.Name, row.SourceSystem, [.. row.Scopes.Select(Enum.Parse<IntegrationScope>)], row.FacilityIds,
                row.ValidUntil)), cancellationToken);

    /// <summary>For a request that only reads.</summary>
    internal Task<T> ReadAsync<T>(
        string? key, IntegrationScope scope, Func<Connector, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken) =>
        ExecuteAsync(key, scope, writes: false, work, cancellationToken);

    /// <summary>For a request that changes something. Writes of one organization wait for each other.</summary>
    internal Task<T> WriteAsync<T>(
        string? key, IntegrationScope scope, Func<Connector, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken) =>
        ExecuteAsync(key, scope, writes: true, work, cancellationToken);

    private async Task<T> ExecuteAsync<T>(
        string? key, IntegrationScope? scope, bool writes, Func<Connector, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        if (key?.StartsWith(KeyStart, StringComparison.Ordinal) != true)
        {
            throw Unknown();
        }

        var hash = LinkCode.Hash(key);
        var found = await session.LookUpAsync(LookupKey.IntegrationKeyHash(hash), async token =>
            await context.Connectors.IgnoreQueryFilters().Where(row => row.KeyHash == hash)
                .Select(row => new { row.Id, row.TenantId }).SingleOrDefaultAsync(token), cancellationToken)
            ?? throw Unknown();
        limits.Enter(found.Id);
        return await session.ExecuteAsync(new TenantScope(found.TenantId, null), async token =>
        {
            // Comes before the connection, as in every change of a connection.
            if (writes)
            {
                await context.LockTenantAsync(found.TenantId, token);
            }

            // Whoever takes the key back waits until this request is over, and the next one finds the key closed.
            var connector = await context.Connectors.FromSql(
                $"SELECT * FROM org.connectors WHERE id = {found.Id} FOR SHARE").AsNoTracking().SingleOrDefaultAsync(token);
            if (connector?.IsOpenAt(clock.GetUtcNow()) != true
                || !CryptographicOperations.FixedTimeEquals(connector.KeyHash, hash))
            {
                throw Unknown();
            }

            if (scope is { } needed && !connector.Has(needed))
            {
                throw new RejectedException(RejectionKind.Forbidden, "integration.scope_missing");
            }

            return !writes || await trial.MayWriteAsync(token)
                ? await work(connector, token)
                : throw new RejectedException(RejectionKind.Forbidden, "trial.ended");
        }, cancellationToken);
    }

    /// <summary>The same answer for a key that never was, one that ended and one that was taken back.</summary>
    private static RejectedException Unknown() => new(RejectionKind.UnknownCaller, "integration.key_invalid");
}
