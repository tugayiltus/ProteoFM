using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Messaging;

public enum ConversationKind
{
    /// <summary>Between two members.</summary>
    Direct,

    /// <summary>Between all members of a department.</summary>
    Department,
}

/// <summary>
/// Where members write to each other. Who takes part is never stored: it follows from the memberships of this moment
/// (ADR-0062).
/// </summary>
public sealed class Conversation : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required ConversationKind Kind { get; init; }

    /// <summary>Set exactly for the conversation of a department. Each department has one at most.</summary>
    public Guid? DepartmentId { get; init; }

    /// <summary>The smaller membership of a pair, so that two people have one conversation at most.</summary>
    public Guid? FirstMembershipId { get; init; }

    public Guid? SecondMembershipId { get; init; }

    /// <summary>The number of the latest message. The numbers have no gaps.</summary>
    public long LastSequence { get; set; }

    public DateTimeOffset? LastMessageAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>One message. It is only added, never changed.</summary>
public sealed class ConversationMessage : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ConversationId { get; init; }

    /// <summary>Counts from one inside the conversation.</summary>
    public required long Sequence { get; init; }

    public required Guid AuthorId { get; init; }

    /// <summary>Empty when the message has only files.</summary>
    public required string Text { get; init; }

    /// <summary>The memberships that the message names.</summary>
    public required List<Guid> MentionedIds { get; init; }

    /// <summary>A link to work. Whoever may not see the work does not learn which one it is.</summary>
    public Guid? WorkOrderId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>How far a person has read a conversation, and whether they want to hear of it.</summary>
public sealed class ConversationReceipt : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid ConversationId { get; init; }

    public required Guid UserId { get; init; }

    public long ReadSequence { get; init; }

    public bool IsMuted { get; init; }
}

/// <summary>When a live connection of a person was last open. It says nothing about their duty.</summary>
public sealed class PersonPresence : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required DateTimeOffset LastSeenAt { get; init; }
}
