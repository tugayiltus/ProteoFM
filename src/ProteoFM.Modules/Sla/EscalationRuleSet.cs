using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Sla;

/// <summary>Who hears about an escalation. The roles count at the facility of the work.</summary>
public enum EscalationRecipient
{
    Assignee,
    Planner,
    FacilityAdmin,
    OrgAdmin,
}

/// <param name="Percent">The part of the time for the resolution that has passed. More than 100 is after the target.</param>
/// <param name="Recipients">At least one.</param>
/// <param name="Handover">Who gets the work at this moment, after the recipients were told. Empty leaves it.</param>
public sealed record EscalationLevel(
    int Percent, IReadOnlyList<EscalationRecipient> Recipients, EscalationTarget? Handover = null);

/// <summary>Exactly one of both.</summary>
/// <param name="TeamId">The team whose queue gets the work.</param>
/// <param name="AssigneeId">The membership of the technician who gets the work.</param>
public sealed record EscalationTarget(Guid? TeamId, Guid? AssigneeId);

/// <summary>
/// Up to three levels, for the organization or for one facility. The rules of a facility replace those of the
/// organization. A period copies them at its start, so a change never touches work that is running.
/// </summary>
public sealed class EscalationRuleSet : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>Empty for every facility that has no rules of its own.</summary>
    public required Guid? FacilityId { get; init; }

    /// <summary>In rising order. The first one is level 1.</summary>
    public required List<EscalationLevel> Levels { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
