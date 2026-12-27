using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Security;

/// <summary>
/// One shift gives the open incidents of a facility to the next. They go over when the receiver accepts them, and until then
/// they stay with whoever has them. So there is no moment in which nobody answers for one.
/// </summary>
public sealed class SecurityHandover : ITenantOwned
{
    internal const string Subject = "security_handover";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid FacilityId { get; init; }

    /// <summary>What the people call the shift that ends, for example "Night".</summary>
    public required string Shift { get; init; }

    public required Guid FromUserId { get; init; }

    public required Guid ToUserId { get; init; }

    public string? Note { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? AcceptedAt { get; set; }

    public DateTimeOffset? WithdrawnAt { get; set; }
}

/// <summary>An incident that went over with a handover. It is written when the receiver accepts.</summary>
public sealed class SecurityHandoverIncident : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid HandoverId { get; init; }

    public required Guid IncidentId { get; init; }

    public required Guid FacilityId { get; init; }
}
