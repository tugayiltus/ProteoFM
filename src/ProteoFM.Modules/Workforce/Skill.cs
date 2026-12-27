using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Workforce;

/// <summary>Something that a person has to be able to do for some kinds of work.</summary>
public sealed class Skill : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    /// <summary>The kinds of work that need it. Checked when they are written, and only compared after that.</summary>
    public required List<Guid> WorkTypeIds { get; set; }

    /// <summary>
    /// True when having the skill is not enough: a <see cref="Qualification"/> has to be valid for the whole time of the work.
    /// </summary>
    public bool NeedsQualification { get; set; }

    /// <summary>A skill out of use is needed by no work.</summary>
    public bool IsActive { get; set; } = true;

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}

/// <summary>What a person can do. Without a profile a person has no skill and does every kind of work.</summary>
public sealed class WorkforceProfile : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required Guid MembershipId { get; init; }

    public required List<Guid> SkillIds { get; set; }

    /// <summary>The only kinds of work that the person does. Empty: every kind.</summary>
    public required List<Guid> WorkTypeIds { get; set; }

    public int Version { get; set; } = 1;
}
