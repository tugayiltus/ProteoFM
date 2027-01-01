using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Integrations;

/// <summary>What an outside system can be told.</summary>
public enum WebhookEvent
{
    /// <summary>A person asked for it. It always goes out.</summary>
    Test,
    OrderSent,
    OrderCancelled,
}

public enum DeliveryState
{
    Waiting,
    Sent,

    /// <summary>In the queue of errors. The worker repeats it while <see cref="Delivery.NextTryAt"/> is set.</summary>
    Failed,
}

/// <summary>One message to the address of a connection.</summary>
public sealed class Delivery : ITenantOwned
{
    internal const string Subject = "delivery";

    /// <summary>So much of the answer is kept.</summary>
    internal const int MostAnswer = 500;

    /// <summary>The receiver finds the same number in every attempt.</summary>
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ConnectorId { get; init; }

    public required WebhookEvent EventType { get; init; }

    /// <summary>What is sent, character for character. The signature belongs to it.</summary>
    public required string Payload { get; init; }

    public DeliveryState State { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset? NextTryAt { get; set; }

    /// <summary>The kind of the last error, never an address or a text of the receiver.</summary>
    public string? LastError { get; set; }

    /// <summary>The status of the last answer.</summary>
    public int? AnswerStatus { get; set; }

    /// <summary>The start of the last answer. Only whoever handles connections reads it.</summary>
    public string? Answer { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? SentAt { get; set; }

    public int Version { get; set; } = 1;
}
