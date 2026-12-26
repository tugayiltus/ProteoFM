using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.IntegrationTests;

/// <summary>A site in UTC with shifts, and helpers to book the time of its people.</summary>
public abstract class ScheduleTestBase(DatabaseFixture database) : MaintenanceTestBase(database)
{
    protected const int Eight = 480;
    protected const int Four = 960;
    protected const int Length = 60;
    private static readonly int[] EveryDay = [1, 2, 3, 4, 5, 6, 7];

    /// <summary>The day after today, so that no shift of it has begun.</summary>
    protected DateOnly Tomorrow => Today.AddDays(1);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Organization.ExecuteAsync(
            "UPDATE org.facilities SET time_zone = 'UTC' WHERE tenant_id = $1", Organization.Id);
    }

    protected static (HttpStatusCode, string) Refused(string code) => (HttpStatusCode.Conflict, code);

    /// <summary>A shift of every day with these people.</summary>
    protected Task<Guid> AddShiftAsync(string name, int start, int end, params Guid[] members) =>
        AddShiftAsync(Organization.FacilityId, name, start, end, members);

    protected async Task<Guid> AddShiftAsync(Guid facility, string name, int start, int end, params Guid[] members)
    {
        var shift = await Planner.PostAsync("shifts", new
        {
            facilityId = facility,
            name,
            startMinute = start,
            endMinute = end,
            weekdays = EveryDay,
        });
        Assert.True(shift.Status == HttpStatusCode.Created, $"shift: {shift.Status} {shift.Body}");
        var saved = await Planner.PutAsync($"shifts/{shift.Id}/members", new { version = shift.Version, memberIds = members });
        Assert.True(saved.Status == HttpStatusCode.OK, $"members: {saved.Status} {saved.Body}");
        return shift.Id;
    }

    protected Task<Guid> AddDayShiftAsync(params Guid[] members) => AddShiftAsync("Day", Eight, Four, members);

    /// <summary>Makes a skill that the ordinary type of work needs.</summary>
    protected async Task<Guid> AddSkillAsync(string name = "Electrician")
    {
        var skill = await Planner.PostAsync("skills", new { name, workTypeIds = new[] { WorkType } });
        Assert.True(skill.Status == HttpStatusCode.Created, $"skill: {skill.Status} {skill.Body}");
        return skill.Id;
    }

    protected async Task SetProfileAsync(Guid member, Guid[] skills, params Guid[] workTypes)
    {
        var saved = await Planner.PutAsync(
            $"workforce/{member}", new { version = 0, skillIds = skills, workTypeIds = workTypes });
        Assert.True(saved.Status == HttpStatusCode.OK, $"profile: {saved.Status} {saved.Body}");
    }

    protected async Task<Guid> AddWorkAsync(Guid? team = null, int? minutes = Length, Guid? assignee = null, Guid? facility = null)
    {
        var created = await Planner.PostAsync("work-orders", new
        {
            facilityId = facility ?? Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            estimateMinutes = minutes,
            assignment = new { assigneeId = assignee, teamId = team },
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"work: {created.Status} {created.Body}");
        return created.Id;
    }

    protected Task<JsonElement> ReadWorkAsync(Guid id) => Planner.ReadAsync($"work-orders/{id}");

    protected async Task<int> WorkVersionAsync(Guid id) => (await ReadWorkAsync(id)).GetProperty("version").GetInt32();

    protected async Task<Answer> TryBookAsync(Guid work, Guid member, DateTimeOffset startsAt, int? minutes = null) =>
        await Planner.PostAsync("bookings", new
        {
            workOrderId = work,
            workOrderVersion = await WorkVersionAsync(work),
            membershipId = member,
            startsAt,
            minutes,
        });

    protected async Task<Answer> BookAsync(Guid work, Guid member, DateTimeOffset startsAt, int? minutes = null)
    {
        var booked = await TryBookAsync(work, member, startsAt, minutes);
        Assert.True(booked.Status == HttpStatusCode.Created, $"booking: {booked.Status} {booked.Body}");
        return booked;
    }

    protected static Task<Answer> MoveAsync(
        OrganizationClient planner, Answer booking, Guid member, DateTimeOffset startsAt)
    {
        ArgumentNullException.ThrowIfNull(planner);
        ArgumentNullException.ThrowIfNull(booking);
        return planner.PostAsync(
            $"bookings/{booking.Id}/move", new { version = booking.Version, membershipId = member, startsAt });
    }

    protected Task<JsonElement> ReadCapacityAsync(DateOnly from, int days = 1, string filter = "") =>
        Planner.ReadAsync(
            $"work-schedule/capacity?facilityId={Organization.FacilityId}&from={Text(from)}&days={days}{filter}");

    /// <summary>The shifts of a person that start on this day.</summary>
    protected async Task<IReadOnlyList<JsonElement>> ShiftsOfAsync(Guid member, DateOnly day)
    {
        var people = ItemsOf(await ReadCapacityAsync(day));
        return [.. people.Single(row => row.GetProperty("id").GetGuid() == member)
            .GetProperty("shifts").EnumerateArray().Where(row => TextOf(row, "on") == Text(day))];
    }

    protected async Task<(int Booked, int Left)> LoadAsync(Guid member, DateOnly day) =>
        LoadOf(Assert.Single(await ShiftsOfAsync(member, day)));

    protected static (int Booked, int Left) LoadOf(JsonElement shift) =>
        (shift.GetProperty("bookedMinutes").GetInt32(), shift.GetProperty("leftMinutes").GetInt32());

    protected async Task<IReadOnlyList<JsonElement>> ReadPoolAsync(string filter = "") => ItemsOf(
        await Planner.ReadAsync($"work-schedule/pool?facilityId={Organization.FacilityId}{filter}"));

    protected static Guid WorkOf(JsonElement row) => row.GetProperty("work").GetProperty("id").GetGuid();

    protected async Task SetModeAsync(string mode)
    {
        var path = $"assignment-policies/{Organization.FacilityId}";
        var version = (await Planner.ReadAsync(path)).GetProperty("version").GetInt32();
        var saved = await Planner.PutAsync(path, new { version, mode });
        Assert.True(saved.Status == HttpStatusCode.OK, $"mode: {saved.Status} {saved.Body}");
    }

    protected async Task<long> CountAsync(string table, string condition = "true") => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM {table} WHERE tenant_id = $1 AND {condition}", Organization.Id))!;

    protected static Guid? AssigneeOf(JsonElement work) =>
        work.GetProperty("assignee") is { ValueKind: JsonValueKind.Object } person ? person.GetProperty("id").GetGuid() : null;

    /// <summary>How often the person was told that work is theirs.</summary>
    protected async Task<long> NotesOfAsync(Guid member) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.notifications WHERE tenant_id = $1 AND kind = 'Assigned' "
        + "AND user_id = (SELECT user_id FROM identity.memberships WHERE id = $2)", Organization.Id, member))!;

    /// <summary>Lets the assistant look at every site that is due.</summary>
    protected async Task AssignAutomaticallyAsync()
    {
        await using var worker = CreateWorker();
        await worker.GetRequiredService<AssignmentSweep>().RunAsync(Token);
    }
}
