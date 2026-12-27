namespace ProteoFM.Modules.Workforce;

/// <summary>A person who may do the work by right, with what the other filters and the order need.</summary>
/// <param name="EarliestStart">When enough time in one piece begins. Null when there is none.</param>
/// <param name="BookedMinutes">The bookings in the time that is looked at.</param>
public sealed record Candidate(
    Guid MembershipId, bool DoesWorkType, bool HasSkills, DateTimeOffset? EarliestStart, int BookedMinutes);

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

        List<Candidate> left = [.. people.Where(person => person.DoesWorkType)];
        if (left.Count == 0)
        {
            return new CandidateChoice(null, ScheduleRefusals.NoWorkType);
        }

        left.RemoveAll(person => !person.HasSkills);
        if (left.Count == 0)
        {
            return new CandidateChoice(null, ScheduleRefusals.NoSkill);
        }

        var first = left.Where(person => person.EarliestStart is not null)
            .OrderBy(person => person.EarliestStart).ThenBy(person => person.BookedMinutes)
            .ThenBy(person => person.MembershipId).FirstOrDefault();
        return new CandidateChoice(first, first is null ? ScheduleRefusals.NoTime : null);
    }
}
