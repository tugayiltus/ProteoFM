using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Workforce;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Integrations;

/// <summary>
/// A period of a person. It has no place for a reason, and a field that is not named here is refused with the whole entry.
/// </summary>
/// <param name="Person">The number of the person in the outside system.</param>
/// <param name="EndsAt">Does not belong to the period. At most 366 days after the start.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OutsidePeriod(
    [property: JsonRequired] string Person, [property: JsonRequired] DateTimeOffset StartsAt,
    [property: JsonRequired] DateTimeOffset EndsAt, [property: JsonRequired] OutsideState State);

/// <summary>The proof of a skill. The document itself does not come along, and a field that is not named here is refused.</summary>
/// <param name="Person">The number of the person in the outside system.</param>
/// <param name="Skill">The name of one of our skills.</param>
/// <param name="ValidUntil">The last day. Left out: it does not end.</param>
/// <param name="IsWithdrawn">True when the proof does not count any more.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OutsideProof(
    [property: JsonRequired] string Person, [property: JsonRequired] string Skill,
    [property: JsonRequired] DateOnly ValidFrom, DateOnly? ValidUntil = null, bool IsWithdrawn = false);

/// <summary>
/// Keeps what an outside system says about our people beside our own plan (ADR-0081). It overwrites nothing. What does not
/// fit waits for a planner.
/// </summary>
public sealed class PeopleInbox(
    ProteoDbContext context, AssignmentRules assignments, BookingRules rules, OutsideComparison comparison,
    TimeProvider clock)
{
    private const int LongestDays = 366;
    private const int FarthestYears = 50;

    internal async Task ApplyPeriodAsync(InboxEvent entry, OutsidePeriod content, CancellationToken cancellationToken)
    {
        const string Field = "availability";
        var (startsAt, endsAt) = (content.StartsAt.ToUniversalTime(), content.EndsAt.ToUniversalTime());
        var errors = new Dictionary<string, string[]>();
        errors.CheckText($"{Field}.person", content.Person, Lengths.Key);
        CheckDay(errors, $"{Field}.startsAt", DateOnly.FromDateTime(startsAt.UtcDateTime));
        if (!Enum.IsDefined(content.State))
        {
            errors[$"{Field}.state"] = ["not_supported"];
        }

        if (endsAt <= startsAt || endsAt - startsAt > TimeSpan.FromDays(LongestDays))
        {
            errors[$"{Field}.endsAt"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        var person = await HoldPersonAsync(entry, content.Person, $"{Field}.person", cancellationToken);
        var row = await context.OutsideAvailabilities.SingleOrDefaultAsync(
            one => one.SourceSystem == entry.SourceSystem && one.RecordKey == entry.ExternalKey, cancellationToken);
        if (row is null)
        {
            row = new OutsideAvailability
            {
                Id = Guid.CreateVersion7(),
                TenantId = entry.TenantId,
                OutsidePersonId = person.Id,
                MembershipId = person.MembershipId,
                SourceSystem = entry.SourceSystem,
                RecordKey = entry.ExternalKey,
                ReceivedAt = clock.GetUtcNow(),
                StartsAt = startsAt,
                EndsAt = endsAt,
                State = content.State,
            };
            context.Add(row);
        }
        else
        {
            RequireSamePerson(row, person, $"{Field}.person");
            if ((row.StartsAt, row.EndsAt, row.State) == (startsAt, endsAt, content.State))
            {
                return;
            }

            (row.StartsAt, row.EndsAt, row.State) = (startsAt, endsAt, content.State);
            row.ReceivedAt = clock.GetUtcNow();
        }

        row.Judge(await comparison.CompareAsync(row, cancellationToken));
    }

    internal async Task ApplyProofAsync(InboxEvent entry, OutsideProof content, CancellationToken cancellationToken)
    {
        const string Field = "certificate";
        var errors = new Dictionary<string, string[]>();
        errors.CheckText($"{Field}.person", content.Person, Lengths.Key);
        errors.CheckText($"{Field}.skill", content.Skill, Lengths.Name);
        CheckDay(errors, $"{Field}.validFrom", content.ValidFrom);
        CheckDay(errors, $"{Field}.validUntil", content.ValidUntil);
        if (content.ValidUntil < content.ValidFrom)
        {
            errors[$"{Field}.validUntil"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        var person = await HoldPersonAsync(entry, content.Person, $"{Field}.person", cancellationToken);
        var name = content.Skill.Trim();
        var skillId = await context.Skills.Where(one => one.Name == name).Select(one => (Guid?)one.Id)
            .SingleOrDefaultAsync(cancellationToken) ?? throw FieldChecks.NotSupported($"{Field}.skill");
        var row = await context.OutsideCertificates.SingleOrDefaultAsync(
            one => one.SourceSystem == entry.SourceSystem && one.RecordKey == entry.ExternalKey, cancellationToken);
        if (row is null)
        {
            row = new OutsideCertificate
            {
                Id = Guid.CreateVersion7(),
                TenantId = entry.TenantId,
                OutsidePersonId = person.Id,
                MembershipId = person.MembershipId,
                SourceSystem = entry.SourceSystem,
                RecordKey = entry.ExternalKey,
                ReceivedAt = clock.GetUtcNow(),
                SkillId = skillId,
                ValidFrom = content.ValidFrom,
                ValidUntil = content.ValidUntil,
                IsWithdrawn = content.IsWithdrawn,
            };
            context.Add(row);
        }
        else
        {
            RequireSamePerson(row, person, $"{Field}.person");
            if ((row.SkillId, row.ValidFrom, row.ValidUntil, row.IsWithdrawn)
                == (skillId, content.ValidFrom, content.ValidUntil, content.IsWithdrawn))
            {
                return;
            }

            (row.SkillId, row.ValidFrom, row.ValidUntil, row.IsWithdrawn) =
                (skillId, content.ValidFrom, content.ValidUntil, content.IsWithdrawn);
            row.ReceivedAt = clock.GetUtcNow();
        }

        row.Judge(await comparison.CompareAsync(row, cancellationToken));
    }

    /// <summary>
    /// Finds the person behind the outside number. Only somebody who does work at the site of the entry counts, so a
    /// connection says nothing about people of other sites. No booking of the person comes in between.
    /// </summary>
    private async Task<OutsidePerson> HoldPersonAsync(
        InboxEvent entry, string outsideId, string field, CancellationToken cancellationToken)
    {
        var id = outsideId.Trim();
        var technicians = assignments.TechniciansOf(entry.FacilityId, default);
        var person = await context.OutsidePeople.AsNoTracking().SingleOrDefaultAsync(
            row => row.SourceSystem == entry.SourceSystem && row.OutsideId == id
                && technicians.Any(member => member.Id == row.MembershipId), cancellationToken)
            ?? throw FieldChecks.NotSupported(field);
        await rules.HoldPersonAsync(person.MembershipId, cancellationToken);
        return person;
    }

    private static void RequireSamePerson(OutsideEntry row, OutsidePerson person, string field)
    {
        if (row.OutsidePersonId != person.Id)
        {
            throw FieldChecks.NotSupported(field);
        }
    }

    private void CheckDay(Dictionary<string, string[]> errors, string field, DateOnly? day)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (day < today.AddYears(-FarthestYears) || day > today.AddYears(FarthestYears))
        {
            errors[field] = ["not_supported"];
        }
    }
}
