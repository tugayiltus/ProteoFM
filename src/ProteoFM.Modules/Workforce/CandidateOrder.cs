namespace ProteoFM.Modules.Workforce;

/// <summary>A person who may do the work by right, with what the other filters and the order need.</summary>
/// <param name="EarliestStart">When enough time in one piece begins. Null when there is none.</param>
/// <param name="BookedMinutes">The bookings in the time that is looked at.</param>
public sealed record Candidate(
    Guid MembershipId, bool DoesWorkType, bool HasSkills, DateTimeOffset? EarliestStart, int BookedMinutes)
{
    /// <summary>Whether the place of the work belongs to the area of the person.</summary>
    public bool ServesZone { get; init; } = true;

    /// <summary>False when the person has time, but only while a needed qualification is not valid.</summary>
    public bool IsQualified { get; init; } = true;

    /// <summary>Whether the person passes every filter. Only such people are compared with each other.</summary>
    public bool IsSuitable =>
        ServesZone && DoesWorkType && HasSkills && IsQualified && EarliestStart is not null;
}

/// <summary>The chosen person, or the first filter that left nobody.</summary>
public sealed record CandidateChoice(Candidate? Candidate, string? Refusal);

/// <summary>Chooses one person by fixed rules, so that the same data always give the same person (ADR-0052).</summary>
public static class CandidateOrder
{
    public static CandidateChoice Choose(IReadOnlyCollection<Candidate> people)
    {
        if (people.Count == 0)
        {
            return new CandidateChoice(null, ScheduleRefusals.NoPermission);
        }

        List<Candidate> left = [.. people.Where(person => person.ServesZone)];
        if (left.Count == 0)
        {
            return new CandidateChoice(null, ScheduleRefusals.NoZone);
        }

        left.RemoveAll(person => !person.DoesWorkType);
        if (left.Count == 0)
        {
            return new CandidateChoice(null, ScheduleRefusals.NoWorkType);
        }

        left.RemoveAll(person => !person.HasSkills);
        if (left.Count == 0)
        {
            return new CandidateChoice(null, ScheduleRefusals.NoSkill);
        }

        left.RemoveAll(person => !person.IsQualified);
        if (left.Count == 0)
        {
            return new CandidateChoice(null, ScheduleRefusals.NotQualified);
        }

        var first = left.Where(person => person.IsSuitable)
            .OrderBy(person => person.EarliestStart).ThenBy(person => person.BookedMinutes)
            .ThenBy(person => person.MembershipId).FirstOrDefault();
        return new CandidateChoice(first, first is null ? ScheduleRefusals.NoTime : null);
    }
}
