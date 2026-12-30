using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Costs;

/// <summary>
/// What an hour of work costs from a day on: of one person, of everybody with a skill, or of everybody at a site. Exactly one
/// of the three is set. A row is never changed; a new row replaces it from its own first day on (ADR-0068).
/// </summary>
public sealed class RateVersion : ITenantOwned
{
    public const string Subject = "cost_rate";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public Guid? MembershipId { get; init; }

    public Guid? SkillId { get; init; }

    public Guid? FacilityId { get; init; }

    public required decimal HourlyRate { get; init; }

    public required string Currency { get; init; }

    public required DateOnly StartsOn { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>Chooses the rate of a piece of work.</summary>
public static class RateBook
{
    /// <summary>
    /// The rate of the person comes first, then the one of a skill that the work needs and the person has, then the one of the
    /// site. Of several skills the dearest counts. Of two versions of one owner the later first day counts, and for the same
    /// day the one that was written later.
    /// </summary>
    public static RateVersion? Find(
        IReadOnlyCollection<RateVersion> rates, DateOnly day, Guid? membershipId, IReadOnlyCollection<Guid> skillIds,
        Guid facilityId)
    {
        ArgumentNullException.ThrowIfNull(rates);
        ArgumentNullException.ThrowIfNull(skillIds);
        return (membershipId is null ? null : Current(row => row.MembershipId == membershipId))
            ?? skillIds.Distinct().Select(id => Current(row => row.SkillId == id)).OfType<RateVersion>()
                .OrderByDescending(row => row.HourlyRate).ThenBy(row => row.Id).FirstOrDefault()
            ?? Current(row => row.FacilityId == facilityId);

        RateVersion? Current(Func<RateVersion, bool> belongs) => rates.Where(row => row.StartsOn <= day && belongs(row))
            .OrderByDescending(row => row.StartsOn).ThenByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .FirstOrDefault();
    }
}
