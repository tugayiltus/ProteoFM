using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Integrations;

public enum ConnectorStatus
{
    Active,
    Expired,
    Revoked,
}

/// <param name="Id">The connection.</param>
/// <param name="Name">What people call it.</param>
/// <param name="SourceSystem">The short name of the outside system. What it sends belongs to this name.</param>
/// <param name="Scopes">What the key can do.</param>
/// <param name="FacilityIds">The sites where it can do that.</param>
/// <param name="Status">Whether the key works.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="ValidUntil">The end of the key.</param>
/// <param name="RevokedAt">When it was closed, or empty.</param>
/// <param name="WebhookAddress">Where messages go, or empty.</param>
/// <param name="WebhookEvents">What the system is told about.</param>
/// <param name="Version">Has to come back with every change.</param>
public sealed record ConnectorItem(
    Guid Id, string Name, string SourceSystem, IReadOnlyList<IntegrationScope> Scopes, IReadOnlyList<Guid> FacilityIds,
    ConnectorStatus Status, DateTimeOffset CreatedAt, DateTimeOffset ValidUntil, DateTimeOffset? RevokedAt,
    string? WebhookAddress, IReadOnlyList<WebhookEvent> WebhookEvents, int Version);

/// <param name="Name">What people call it.</param>
/// <param name="SourceSystem">Small letters, digits and single hyphens. It never changes.</param>
/// <param name="Scopes">At least one. Costs also need the scope for the datasets.</param>
/// <param name="FacilityIds">From 1 to 200 sites.</param>
/// <param name="ValidDays">From 1 to 366.</param>
public sealed record NewConnector(
    string Name, string SourceSystem, IReadOnlyList<IntegrationScope> Scopes, IReadOnlyList<Guid> FacilityIds, int ValidDays);

/// <param name="Version">The version that was seen.</param>
/// <param name="ValidDays">From 1 to 366, counted from now.</param>
public sealed record KeyReplacement(int Version, int ValidDays);

/// <param name="Connector">The connection.</param>
/// <param name="Key">The key. It cannot be read again later.</param>
public sealed record IssuedKey(ConnectorItem Connector, string Key);

/// <param name="Version">The version that was seen.</param>
/// <param name="Address">An address at a host that the operator approved. Empty stops the messages.</param>
/// <param name="Events">At least one with an address. The test cannot be chosen.</param>
/// <param name="NewSecret">Whether the secret is replaced although the address stays.</param>
public sealed record WebhookChange(int Version, string? Address, IReadOnlyList<WebhookEvent> Events, bool NewSecret);

/// <param name="Connector">The connection.</param>
/// <param name="Secret">The secret that signs the messages, or empty when it stays. It cannot be read again later.</param>
public sealed record WebhookSettings(ConnectorItem Connector, string? Secret);

/// <summary>Makes connections for outside systems, gives them a new key and closes them.</summary>
public sealed partial class ConnectorService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    ApprovedDestinations destinations, WebhookSecrets secrets, TimeProvider clock)
{
    private const int MostValidDays = 366;
    private const int MostSites = 200;

    public Task<Page<ConnectorItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            var rows = await context.Connectors.AsNoTracking().OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ConnectorItem>([.. rows.Select(Describe)], await context.Connectors.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ConnectorItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageIntegrations, async token => Describe(await context.FindConnectorAsync(id, token)),
            cancellationToken);

    public Task<IssuedKey> CreateAsync(
        ActiveSession active, NewConnector input, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        Check(input);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            var sites = input.FacilityIds.Distinct().ToList();
            if (await context.Facilities.CountAsync(row => sites.Contains(row.Id) && row.IsActive, token) != sites.Count)
            {
                throw FieldChecks.NotSupported("facilityIds");
            }

            if (await context.Connectors.AnyAsync(
                row => row.SourceSystem == input.SourceSystem && row.RevokedAt == null, token))
            {
                throw new RejectedException(RejectionKind.Conflict, "integration.source_taken");
            }

            var secret = CreateKey();
            var now = clock.GetUtcNow();
            var connector = new Connector
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = input.Name.Trim(),
                SourceSystem = input.SourceSystem,
                KeyHash = LinkCode.Hash(secret),
                Scopes = [.. input.Scopes.Distinct().Order().Select(scope => scope.ToString())],
                FacilityIds = sites,
                CreatedBy = active.UserId,
                CreatedAt = now,
                ValidUntil = now.AddDays(input.ValidDays),
            };
            context.Add(connector);
            events.Audit("connector.created", Connector.Subject, connector.Id, active.UserId,
                new { connector.SourceSystem, connector.Scopes, connector.FacilityIds, connector.ValidUntil });
            idempotency.Complete(key, $"{collection}/{connector.Id}");
            await context.SaveChangesAsync(token);
            return new IssuedKey(Describe(connector), secret);
        }, cancellationToken);
    }

    /// <summary>Gives the connection a new key. The one before opens nothing from this moment.</summary>
    public Task<IssuedKey> ReplaceKeyAsync(
        ActiveSession active, Guid id, KeyReplacement input, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.ValidDays is < 1 or > MostValidDays)
        {
            throw FieldChecks.NotSupported("validDays");
        }

        return ChangeAsync(active, id, input.Version, key, collection, connector =>
        {
            var secret = CreateKey();
            connector.KeyHash = LinkCode.Hash(secret);
            connector.ValidUntil = clock.GetUtcNow().AddDays(input.ValidDays);
            events.Audit("connector.key_replaced", Connector.Subject, id, active.UserId, new { input.ValidDays });
            return new IssuedKey(Describe(connector), secret);
        }, cancellationToken);
    }

    /// <summary>Closes the connection for good. A new one for the same system can follow.</summary>
    public Task<ConnectorItem> RevokeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken) =>
        ChangeAsync(active, id, version, key, collection, connector =>
        {
            connector.RevokedAt = clock.GetUtcNow();
            (connector.WebhookAddress, connector.WebhookSecret, connector.WebhookEvents) = (null, null, []);
            events.Audit("connector.revoked", Connector.Subject, id, active.UserId);
            return Describe(connector);
        }, cancellationToken);

    /// <summary>A new address always gets a new secret, so the one before learns nothing that opens the next.</summary>
    public Task<WebhookSettings> SetWebhookAsync(
        ActiveSession active, Guid id, WebhookChange input, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        Check(input);
        return ChangeAsync(active, id, input.Version, key, collection, connector =>
        {
            string? secret = null;
            if (input.Address is null)
            {
                connector.WebhookSecret = null;
            }
            else if (input.NewSecret || input.Address != connector.WebhookAddress)
            {
                var issued = LinkCode.Create();
                (secret, connector.WebhookSecret) = (issued, secrets.Protect(connector.TenantId, id, input.Address, issued));
            }

            connector.WebhookAddress = input.Address;
            connector.WebhookEvents = [.. input.Events.Distinct().Order().Select(name => name.ToString())];
            events.Audit("connector.webhook_changed", Connector.Subject, id, active.UserId,
                new
                {
                    // The rest of an address can be a secret of the receiver.
                    Host = input.Address is null ? null : new Uri(input.Address).Host,
                    connector.WebhookEvents,
                    HasNewSecret = secret is not null,
                });
            return new WebhookSettings(Describe(connector), secret);
        }, cancellationToken);
    }

    /// <summary>A request with the old key holds the row while it runs, so nothing follows after the answer to this.</summary>
    private Task<T> ChangeAsync<T>(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, Func<Connector, T> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            var connector = await context.FindOpenConnectorAsync(id, version, token);
            connector.Version++;
            var result = change(connector);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveChangesAsync(token);
            if (connector.RevokedAt is not null)
            {
                // Nobody can read them any more.
                await context.DatasetSnapshots.Where(row => row.ConnectorId == id).ExecuteDeleteAsync(token);
            }

            return result;
        }, cancellationToken);

    private static string CreateKey() => IntegrationAccess.KeyStart + LinkCode.Create();

    private static void Check(NewConnector input)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", input.Name, Lengths.Name);
        if (input.SourceSystem is not { Length: <= Lengths.Code } || !SourceName().IsMatch(input.SourceSystem))
        {
            errors["sourceSystem"] = ["not_supported"];
        }

        if (input.Scopes is not { Count: > 0 }
            || (input.Scopes.Contains(IntegrationScope.ReadCosts) && !input.Scopes.Contains(IntegrationScope.ReadDatasets)))
        {
            errors["scopes"] = ["not_supported"];
        }

        if (input.FacilityIds is not { Count: > 0 and <= MostSites })
        {
            errors["facilityIds"] = ["not_supported"];
        }

        if (input.ValidDays is < 1 or > MostValidDays)
        {
            errors["validDays"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private void Check(WebhookChange input)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Events is null || input.Events.Contains(WebhookEvent.Test)
            || input.Events.Count == 0 != input.Address is null)
        {
            errors["events"] = ["not_supported"];
        }

        if (input.Address is { } address)
        {
            if (address.Length > Lengths.Authority || !Uri.TryCreate(address, UriKind.Absolute, out var uri)
                || !ApprovedDestinations.IsWebAddress(uri) || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            {
                errors["address"] = ["invalid"];
            }
            else if (!destinations.Allows(uri))
            {
                errors["address"] = ["destination_not_approved"];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*\\z", RegexOptions.CultureInvariant)]
    private static partial Regex SourceName();

    private ConnectorItem Describe(Connector row) => new(
        row.Id, row.Name, row.SourceSystem, [.. row.Scopes.Select(Enum.Parse<IntegrationScope>)], row.FacilityIds,
        row.RevokedAt is not null ? ConnectorStatus.Revoked
            : row.IsOpenAt(clock.GetUtcNow()) ? ConnectorStatus.Active : ConnectorStatus.Expired,
        row.CreatedAt, row.ValidUntil, row.RevokedAt, row.WebhookAddress,
        [.. row.WebhookEvents.Select(Enum.Parse<WebhookEvent>)], row.Version);
}

internal static class ConnectorQueries
{
    public static async Task<Connector> FindConnectorAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        await context.Connectors.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    /// <summary>Nothing goes to a connection that was closed or whose time is over, and nothing is fetched for it.</summary>
    public static void RequireOpen(this Connector connector, DateTimeOffset now)
    {
        if (!connector.IsOpenAt(now))
        {
            throw new RejectedException(
                RejectionKind.Conflict, connector.RevokedAt is null ? "integration.expired" : "integration.revoked");
        }
    }

    /// <summary>Comes after the lock of the organization.</summary>
    public static async Task<Connector> FindOpenConnectorAsync(
        this ProteoDbContext context, Guid id, int version, CancellationToken cancellationToken)
    {
        var connector = await context.FindConnectorAsync(id, cancellationToken);
        return connector switch
        {
            _ when connector.Version != version => throw new RejectedException(RejectionKind.Conflict, "version.conflict"),
            { RevokedAt: not null } => throw new RejectedException(RejectionKind.Conflict, "integration.revoked"),
            _ => connector,
        };
    }
}
