using System.ComponentModel.DataAnnotations;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Security;

/// <summary>
/// Somebody from outside who came to a facility. It keeps the name, the person visited and the two times, because the people
/// at the door need no more: no number of an identity card, no telephone, no photo.
/// </summary>
public sealed class SecurityVisitor : ITenantOwned
{
    internal const string Subject = "security_visitor";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    public required string Name { get; init; }

    /// <summary>The member whom the visit is for. Cleared together with the personal data of that member.</summary>
    public Guid? HostUserId { get; set; }

    public required DateTimeOffset ArrivedAt { get; init; }

    public DateTimeOffset? LeftAt { get; set; }

    public required Guid RecordedBy { get; init; }

    /// <summary>When the row is deleted, whether the visitor was signed out or not.</summary>
    public required DateTimeOffset ClearAt { get; init; }
}

public sealed class SecurityOptions
{
    public const string Section = "Security";

    private const int LongestRetention = 365;

    /// <summary>How many days after the arrival a visitor is deleted.</summary>
    [Range(1, LongestRetention)]
    public int VisitorRetentionDays { get; init; } = 30;
}
