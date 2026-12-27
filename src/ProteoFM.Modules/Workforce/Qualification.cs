using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>
/// The proof that a person has a skill, for the days on which it is valid. A renewal is a new record, so nobody rewrites
/// what was valid before (ADR-0061).
/// </summary>
public sealed class Qualification : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    public required Guid SkillId { get; init; }

    /// <summary>The first day, in the time zone of the site where the work is.</summary>
    public required DateOnly ValidFrom { get; init; }

    /// <summary>The last day. Empty: it does not end.</summary>
    public required DateOnly? ValidUntil { get; init; }

    /// <summary>The document itself. Empty while nobody has added one.</summary>
    public Guid? FileId { get; set; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}
