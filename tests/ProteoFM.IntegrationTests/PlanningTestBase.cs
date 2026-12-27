using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Helpers for zones, qualifications, leave and the list of affected work.</summary>
public abstract class PlanningTestBase(DatabaseFixture database) : ScheduleTestBase(database)
{
    protected static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    /// <summary>A skill that the ordinary type of work needs, together with a valid qualification.</summary>
    protected async Task<Guid> AddQualifiedSkillAsync()
    {
        var skill = await Planner.PostAsync(
            "skills", new { name = "High voltage", workTypeIds = new[] { WorkType }, needsQualification = true });
        Assert.True(skill.Status == HttpStatusCode.Created, $"skill: {skill.Status} {skill.Body}");
        Assert.True(skill.Body.GetProperty("needsQualification").GetBoolean());
        return skill.Id;
    }

    /// <summary>Gives the skill and the qualification that proves it.</summary>
    /// <returns>The qualification.</returns>
    protected async Task<Guid> QualifyAsync(Guid member, Guid skill, DateOnly? validUntil = null)
    {
        await SetProfileAsync(member, [skill]);
        return await AddQualificationAsync(member, skill, Today.AddYears(-1), validUntil);
    }

    protected async Task<Guid> AddQualificationAsync(
        Guid member, Guid skill, DateOnly validFrom, DateOnly? validUntil = null)
    {
        var saved = await Planner.PostAsync(
            $"workforce/{member}/qualifications", new { skillId = skill, validFrom, validUntil });
        Assert.True(saved.Status == HttpStatusCode.OK, $"qualification: {saved.Status} {saved.Body}");
        return saved.Body.EnumerateArray().Single(row => TextOf(row, "validFrom") == Text(validFrom))
            .GetProperty("id").GetGuid();
    }

    protected async Task RemoveQualificationAsync(Guid member, Guid qualification) => Assert.Equal(
        HttpStatusCode.OK, (await Planner.DeleteAsync($"workforce/{member}/qualifications/{qualification}")).Status);

    protected async Task<Guid> AddLocationAsync(string code, Guid? parent = null, string kind = "Building")
    {
        var added = await Admin.PostAsync(
            "locations", new { parentId = parent ?? Organization.FacilityId, kind, code, name = $"Place {code}" });
        Assert.True(added.Status == HttpStatusCode.Created, $"location: {added.Status} {added.Body}");
        return added.Id;
    }

    /// <summary>A zone in the first site. Without a location it is the whole site.</summary>
    /// <returns>The answer to the change of the people, with the present version.</returns>
    protected async Task<Answer> AddZoneAsync(string name, Guid? location, params Guid[] members)
    {
        var zone = await Planner.PostAsync(
            "service-zones", new { name, places = new[] { new { facilityId = Organization.FacilityId, locationId = location } } });
        Assert.True(zone.Status == HttpStatusCode.Created, $"zone: {zone.Status} {zone.Body}");
        var saved = await Planner.PutAsync(
            $"service-zones/{zone.Id}/members", new { version = zone.Version, memberIds = members });
        Assert.True(saved.Status == HttpStatusCode.OK, $"zone members: {saved.Status} {saved.Body}");
        return saved;
    }

    protected async Task<Guid> AddPlacedWorkAsync(
        Guid? location = null, DateTimeOffset? dueAt = null, Guid? assignee = null, Guid? type = null)
    {
        var created = await Planner.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            locationId = location,
            workTypeId = type ?? WorkType,
            priority = "Medium",
            title = "Fuse is hot",
            description = "In the main board.",
            estimateMinutes = Length,
            dueAt,
            assignment = new { assigneeId = assignee },
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"work: {created.Status} {created.Body}");
        return created.Id;
    }

    protected static async Task<Answer> AskForLeaveAsync(OrganizationClient person, DateOnly firstDay, DateOnly lastDay)
    {
        ArgumentNullException.ThrowIfNull(person);
        var leave = await person.PostAsync("leave-requests", new { firstDay, lastDay });
        Assert.True(leave.Status == HttpStatusCode.Created, $"leave: {leave.Status} {leave.Body}");
        Assert.Equal("Waiting", TextOf(leave.Body, "status"));
        return leave;
    }

    /// <summary>What the leave means for the work, as the planner reads it.</summary>
    protected Task<JsonElement> ReadImpactAsync(Guid leave) => Planner.ReadAsync($"leave-requests/{leave}/impact");

    protected static (int Total, int Critical) TotalsOf(JsonElement impact) =>
        (impact.GetProperty("total").GetInt32(), impact.GetProperty("critical").GetInt32());

    protected static IReadOnlyList<JsonElement> ConflictsOf(JsonElement impact) =>
        [.. impact.GetProperty("conflicts").EnumerateArray()];

    protected static IEnumerable<Guid> DeputiesOf(JsonElement conflict) =>
        conflict.GetProperty("deputies").EnumerateArray().Select(row => row.GetProperty("id").GetGuid());

    protected static Task<Answer> DecideAsync(OrganizationClient planner, Answer leave, bool isApproved)
    {
        ArgumentNullException.ThrowIfNull(planner);
        ArgumentNullException.ThrowIfNull(leave);
        return planner.PostAsync($"leave-requests/{leave.Id}/decision", new { version = leave.Version, isApproved });
    }

    protected async Task<JsonElement> ApproveAsync(Answer leave)
    {
        var decided = await DecideAsync(Planner, leave, isApproved: true);
        Assert.True(decided.Status == HttpStatusCode.OK, $"decision: {decided.Status} {decided.Body}");
        Assert.Equal("Approved", TextOf(decided.Body.GetProperty("leave"), "status"));
        return decided.Body;
    }

    /// <summary>The work whose person cannot do it any more, with the reason.</summary>
    protected async Task<IReadOnlyList<(Guid Work, Guid Assignee, string? Reason)>> ReadAffectedAsync() =>
        [.. ItemsOf(await Planner.ReadAsync($"workforce/affected?facilityId={Organization.FacilityId}"))
            .Select(row => (WorkOf(row), row.GetProperty("assigneeId").GetGuid(), TextOf(row, "reason")))];
}
