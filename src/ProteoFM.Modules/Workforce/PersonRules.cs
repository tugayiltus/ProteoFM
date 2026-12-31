using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>A zone as far as it lies in one site.</summary>
internal sealed record ZoneArea(bool IsWholeSite, HashSet<Guid> Locations, HashSet<Guid> People);

/// <summary>
/// What people of one site may do: their zones, kinds of work, skills and qualifications. The right to the work and the
/// time of the person are not part of it (ADR-0061).
/// </summary>
internal sealed class PersonRules(
    Dictionary<Guid, WorkforceProfile> profiles, List<Skill> skills,
    ILookup<(Guid Person, Guid Skill), TimeSlot> valid, List<ZoneArea> zones,
    IReadOnlyDictionary<Guid, HashSet<Guid>> above)
{
    /// <summary>The first condition that the person does not fulfil during the whole time, as a code, or null.</summary>
    public string? RefusalOf(IAssignableWork work, Guid personId, TimeSlot slot) =>
        !Serves(personId, work.LocationId) ? ScheduleRefusals.NoZone
        : !DoesWorkType(personId, work.WorkTypeId) ? ScheduleRefusals.NoWorkType
        : !HasSkills(personId, work.WorkTypeId) ? ScheduleRefusals.NoSkill
        : GapsOf(personId, work.WorkTypeId, slot).Count > 0 ? ScheduleRefusals.NotQualified
        : null;

    /// <summary>
    /// A place in a zone belongs to the people of that zone. A place in no zone belongs to the people without a zone in
    /// this site, because the others serve only their own area.
    /// </summary>
    public bool Serves(Guid personId, Guid? locationId)
    {
        var covering = zones.FindAll(zone =>
            zone.IsWholeSite || (locationId is { } id && zone.Locations.Overlaps(above[id])));
        return covering.Count > 0
            ? covering.Exists(zone => zone.People.Contains(personId))
            : !zones.Exists(zone => zone.People.Contains(personId));
    }

    public bool DoesWorkType(Guid personId, Guid workTypeId) =>
        BookingRules.DoesWorkType(profiles.GetValueOrDefault(personId), workTypeId);

    public bool HasSkills(Guid personId, Guid workTypeId) =>
        BookingRules.HasSkills(profiles.GetValueOrDefault(personId), NeededFor(workTypeId));

    /// <summary>The parts of the period in which a qualification that the work needs is not valid.</summary>
    public IReadOnlyList<TimeSlot> GapsOf(Guid personId, Guid workTypeId, TimeSlot period) =>
        [.. NeededFor(workTypeId).Where(skill => skill.NeedsQualification)
            .SelectMany(skill => ShiftTimes.Free(period, valid[(personId, skill.Id)]))];

    private IEnumerable<Skill> NeededFor(Guid workTypeId) =>
        skills.Where(skill => skill.WorkTypeIds.Contains(workTypeId));
}

/// <summary>Reads the rules for many people and many pieces of work of one site at once.</summary>
public sealed class PersonRulesReader(ProteoDbContext context)
{
    /// <param name="locationIds">The locations of the work.</param>
    internal async Task<PersonRules> ReadAsync(
        Guid facilityId, IReadOnlyCollection<Guid> people, IEnumerable<Guid?> locationIds, TimeZoneInfo zone,
        CancellationToken cancellationToken)
    {
        var profiles = await context.WorkforceProfiles.AsNoTracking()
            .Where(row => people.Contains(row.MembershipId))
            .ToDictionaryAsync(row => row.MembershipId, cancellationToken);
        var skills = await context.Skills.AsNoTracking().Where(row => row.IsActive).ToListAsync(cancellationToken);
        var qualifications = await ReadValidAsync(people, zone, cancellationToken);
        var zones = await ReadZonesAsync(facilityId, cancellationToken);
        // Without a zone nobody asks where a place lies.
        var above = await ReadAboveAsync(
            zones.Count == 0 ? [] : [.. locationIds.OfType<Guid>().Distinct()], cancellationToken);
        return new PersonRules(profiles, skills, qualifications, zones, above);
    }

    /// <param name="last">The last day. Empty: the time does not end.</param>
    internal static TimeSlot SlotOf(DateOnly first, DateOnly? last, TimeZoneInfo zone) => new(
        WorkingTime.ToUtc(first, 0, zone),
        last is { } day ? WorkingTime.ToUtc(day.AddDays(1), 0, zone) : DateTimeOffset.MaxValue);

    /// <summary>When the proofs of the people count, with what outside systems say about them.</summary>
    private async Task<ILookup<(Guid Person, Guid Skill), TimeSlot>> ReadValidAsync(
        IReadOnlyCollection<Guid> people, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        var own = (await context.Qualifications.AsNoTracking()
            .Where(row => people.Contains(row.MembershipId)).ToListAsync(cancellationToken))
            .ToLookup(row => (row.MembershipId, row.SkillId), row => SlotOf(row.ValidFrom, row.ValidUntil, zone));
        var outside = (await context.OutsideCertificates.AsNoTracking()
            .Where(row => people.Contains(row.MembershipId)).ToListAsync(cancellationToken))
            .ToLookup(row => (row.MembershipId, row.SkillId));
        return own.Select(group => group.Key).Union(outside.Select(group => group.Key))
            .SelectMany(key => OutsidePlan
                .Merge([.. own[key]], outside[key], row => SlotOf(row.ValidFrom, row.ValidUntil, zone))
                .Select(slot => (Key: key, Slot: slot)))
            .ToLookup(row => (Person: row.Key.MembershipId, Skill: row.Key.SkillId), row => row.Slot);
    }

    private async Task<List<ZoneArea>> ReadZonesAsync(Guid facilityId, CancellationToken cancellationToken)
    {
        var places = await context.ServiceZonePlaces.AsNoTracking()
            .Where(row => row.FacilityId == facilityId
                && context.ServiceZones.Any(zone => zone.Id == row.ServiceZoneId && zone.IsActive))
            .ToListAsync(cancellationToken);
        var ids = places.Select(row => row.ServiceZoneId).Distinct().ToArray();
        var members = (await context.ServiceZoneMembers.AsNoTracking().Where(row => ids.Contains(row.ServiceZoneId))
            .ToListAsync(cancellationToken)).ToLookup(row => row.ServiceZoneId, row => row.MembershipId);
        return [.. places.GroupBy(row => row.ServiceZoneId).Select(group => new ZoneArea(
            group.Any(row => row.LocationId is null), [.. group.Select(row => row.LocationId).OfType<Guid>()],
            [.. members[group.Key]]))];
    }

    /// <summary>Each location with itself and everything above it.</summary>
    private async Task<Dictionary<Guid, HashSet<Guid>>> ReadAboveAsync(
        Guid[] start, CancellationToken cancellationToken) =>
        start.Length == 0 ? [] : (await context.Database.SqlQuery<PlaceAbove>(
            $"""
            WITH RECURSIVE up AS (
                SELECT id AS location_id, id, parent_id FROM org.location_nodes WHERE id = ANY ({start})
                UNION ALL
                SELECT up.location_id, node.id, node.parent_id
                FROM org.location_nodes node JOIN up ON node.id = up.parent_id)
            SELECT location_id, id FROM up
            """).ToListAsync(cancellationToken))
            .GroupBy(row => row.LocationId).ToDictionary(group => group.Key, group => group.Select(row => row.Id).ToHashSet());

    private sealed record PlaceAbove(Guid LocationId, Guid Id);
}
