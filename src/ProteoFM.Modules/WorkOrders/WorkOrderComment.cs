using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What somebody wrote about a piece of work. Only people who see the work read it, never the portal.</summary>
public sealed class WorkOrderComment : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required Guid AuthorId { get; init; }

    public required string Text { get; init; }

    /// <summary>The memberships of the people the comment is meant for.</summary>
    public required List<Guid> MentionedIds { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
