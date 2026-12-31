using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Integrations;

/// <summary>What the key of a connection can do. Everything that is not listed is refused.</summary>
public enum IntegrationScope
{
    /// <summary>Reads the datasets.</summary>
    ReadDatasets,

    /// <summary>Sees prices and amounts of money in the datasets.</summary>
    ReadCosts,

    /// <summary>Sends orders, and asks which of them arrived.</summary>
    SendOrders,

    /// <summary>Sends the catalogue of parts and what the outside system has of them.</summary>
    SendParts,

    /// <summary>Sends the values of sensors for the channels of its system.</summary>
    SendSamples,

    /// <summary>Sends the events of the machines of its system.</summary>
    SendMachineEvents,

    /// <summary>Gets the cost of work as lines for its ledger. The key itself opens nothing for that.</summary>
    BookCosts,

    /// <summary>Sends when our people are there and which proofs they have, and nothing else about them.</summary>
    SendPeople,
}

/// <summary>
/// One outside system with its own key. The key is no person: it has named scopes at named sites until a day, and nothing
/// that a role gives (ADR-0076).
/// </summary>
public sealed class Connector : ITenantOwned
{
    internal const string Subject = "connector";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; init; }

    /// <summary>
    /// Names the outside system. What it sends belongs to this name, so a new connection of the same system goes on where
    /// the one before stopped.
    /// </summary>
    public required string SourceSystem { get; init; }

    /// <summary>The key itself is not stored.</summary>
    public required byte[] KeyHash { get; set; }

    public required List<string> Scopes { get; init; }

    public required List<Guid> FacilityIds { get; init; }

    /// <summary>The person who made the connection.</summary>
    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ValidUntil { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    /// <summary>Where messages go. Empty while the system is told nothing.</summary>
    public string? WebhookAddress { get; set; }

    /// <summary>Signs the messages. Encrypted, because the signature needs the secret itself.</summary>
    public byte[]? WebhookSecret { get; set; }

    /// <summary>The names of the events that the system is told about.</summary>
    public List<string> WebhookEvents { get; set; } = [];

    public int Version { get; set; } = 1;

    internal bool IsOpenAt(DateTimeOffset now) => RevokedAt is null && ValidUntil > now;

    internal bool Has(IntegrationScope scope) => Scopes.Contains(scope.ToString(), StringComparer.Ordinal);
}
