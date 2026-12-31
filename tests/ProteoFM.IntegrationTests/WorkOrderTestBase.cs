using System.Globalization;
using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with an administrator who plans work, and helpers to create work and people.</summary>
public abstract class WorkOrderTestBase(DatabaseFixture database) : IAsyncLifetime
{
    protected static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");

    private static readonly int[] EveryDay = [1, 2, 3, 4, 5, 6, 7];

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected DatabaseFixture Database => database;

    protected ApiHost Api { get; private set; } = null!;

    protected TestOrganization Organization { get; private set; } = null!;

    protected OrganizationClient Admin { get; set; } = null!;

    protected Guid WorkType { get; private set; }

    /// <summary>More settings of the server, for a test that needs another service.</summary>
    /// <summary>Is deleted with everything in it when the test ends.</summary>
    protected string TemporaryFolder => keys;

    protected virtual IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>();

    public virtual async ValueTask InitializeAsync()
    {
        Api = new ApiHost(database, keys) { Settings = Settings };
        Organization = await TestOrganization.CreateAsync(database);
        Admin = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        WorkType = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", Organization.Id))!;
    }

    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        await Api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    protected static IReadOnlyList<JsonElement> ItemsOf(JsonElement page) => [.. page.GetProperty("items").EnumerateArray()];

    protected static string? TextOf(JsonElement row, string name) => row.GetProperty(name).GetString();

    protected string EmailOf(string name) => $"{name}@{Organization.Slug}.test";

    protected async Task<Person> SignInAsync(string name, Role role)
    {
        await Organization.AddMemberAsync(EmailOf(name), role);
        return new Person(
            new OrganizationClient(await Api.SignInAsync(Organization, EmailOf(name)), Organization),
            await Admin.MemberAsync(EmailOf(name)), EmailOf(name));
    }

    protected async Task<Guid> CreateWorkAsync(
        Guid? assignee = null, Guid? team = null, DateTimeOffset? remindAt = null, OrganizationClient? planner = null)
    {
        var created = await (planner ?? Admin).PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            remindAt,
            assignment = new { assigneeId = assignee, teamId = team },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    /// <summary>Sends a request through the portal and returns its record.</summary>
    protected async Task<Guid> RequestAsync(OrganizationClient requester)
    {
        ArgumentNullException.ThrowIfNull(requester);
        var category = (await Admin.PostAsync(
            "request-categories", new { name = $"Light {Guid.NewGuid():N}", priority = "High" })).Id;
        var created = await requester.PostAsync("requests", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category,
            title = "Lamp is dark",
            description = "The lamp at the door.",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    protected Task<Answer> ActAsync(OrganizationClient person, Guid id, string action) =>
        ActAsync(person, id, action, version => new { version });

    protected async Task<Answer> ActAsync(
        OrganizationClient person, Guid id, string action, Func<int, object> createBody)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(createBody);
        var answer = await person.PostAsync($"work-orders/{id}/{action}", createBody(await VersionAsync(id)));
        Assert.True(answer.Status == HttpStatusCode.OK, $"{action}: {answer.Status} {answer.Body}");
        return answer;
    }

    protected async Task<Guid> CreateTeamAsync(params Guid[] members)
    {
        var team = await Admin.PostAsync("teams", new { facilityId = Organization.FacilityId, name = $"T {Guid.NewGuid():N}" });
        Assert.Equal(HttpStatusCode.Created, team.Status);
        await SetTeamAsync(team.Id, members);
        return team.Id;
    }

    protected async Task SetTeamAsync(Guid team, params Guid[] members)
    {
        var version = (int)(await Organization.ExecuteAsync("SELECT version FROM org.teams WHERE id = $1", team))!;
        var saved = await Admin.PutAsync($"teams/{team}/members", new { version, memberIds = members });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
    }

    /// <summary>Closes a category to everybody but these teams and the people who ask.</summary>
    protected async Task<Answer> MakeSensitiveAsync(Guid category, params Guid[] teams)
    {
        var place = await Admin.ReadAsync($"request-categories/{category}/placement");
        return await Admin.PutAsync($"request-categories/{category}/placement", new
        {
            version = place.GetProperty("version").GetInt32(),
            parentId = place.GetProperty("parentId"),
            position = place.GetProperty("position").GetInt32(),
            description = place.GetProperty("description"),
            icon = place.GetProperty("icon"),
            isSensitive = true,
            teamIds = teams,
        });
    }

    /// <summary>From now on this member sees and does only work of one type.</summary>
    protected async Task LimitToAsync(Guid member, string typeKey)
    {
        var type = await TypeOfAsync(typeKey);
        var version = await Organization.ExecuteAsync("SELECT version FROM identity.memberships WHERE id = $1", member);
        var saved = await Admin.PutAsync($"work-type-grants/{member}", new { version, workTypeIds = new[] { type } });
        Assert.True(saved.Status == HttpStatusCode.OK, $"limit: {saved.Status} {saved.Body}");
    }

    protected async Task<Guid> TypeOfAsync(string key) => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = $2", Organization.Id, key))!;

    protected async Task<Answer> AssignAsync(Guid id, Guid? assignee, Guid? team = null)
    {
        var answer = await Admin.PutAsync(
            $"work-orders/{id}/assignment",
            new { version = await VersionAsync(id), assigneeId = assignee, teamId = team });
        Assert.True(answer.Status == HttpStatusCode.OK, $"assignment: {answer.Status} {answer.Body}");
        return answer;
    }

    protected static Task<Answer> CommentAsync(
        OrganizationClient person, Guid id, string text = "The seal is worn.", params Guid[] mentions)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync($"work-orders/{id}/comments", new { text, mentions });
    }

    protected async Task<Guid> TypeAsync(string key) => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = $2", Organization.Id, key))!;

    protected async Task<int> MemberVersionAsync(Guid member) => (int)(await Organization.ExecuteAsync(
        "SELECT version FROM identity.memberships WHERE id = $1", member))!;

    /// <summary>Lets a member do only work of these types. Without a type the limit goes away.</summary>
    protected async Task LimitAsync(Guid member, params string[] keys)
    {
        var types = new List<Guid>();
        foreach (var key in keys)
        {
            types.Add(await TypeAsync(key));
        }

        var saved = await Admin.PutAsync($"work-type-grants/{member}", new
        {
            version = await MemberVersionAsync(member),
            workTypeIds = keys.Length == 0 ? null : types,
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"limit: {saved.Status} {saved.Body}");
    }

    /// <summary>
    /// A shift of every day from an hour ago to an hour from now, at the time of the first facility.
    /// </summary>
    protected async Task<Guid> AddRunningShiftAsync(params Guid[] members)
    {
        const int Hour = 60;
        const int Day = 24 * Hour;
        var minute = (int)(await Organization.ExecuteAsync(
            "SELECT (extract(hour FROM local) * 60 + extract(minute FROM local))::int "
            + "FROM (SELECT $2 AT TIME ZONE time_zone AS local FROM org.facilities WHERE id = $1) AS site",
            Organization.FacilityId, Api.Clock.GetUtcNow()))!;
        var shift = await Admin.PostAsync("shifts", new
        {
            facilityId = Organization.FacilityId,
            name = "Now",
            startMinute = (minute + Day - Hour) % Day,
            endMinute = (minute + Hour) % Day,
            weekdays = EveryDay,
        });
        Assert.True(shift.Status == HttpStatusCode.Created, $"shift: {shift.Status} {shift.Body}");
        await SetShiftAsync(shift.Id, shift.Version, members);
        return shift.Id;
    }

    protected async Task SetShiftAsync(Guid shift, int version, params Guid[] members)
    {
        var saved = await Admin.PutAsync($"shifts/{shift}/members", new { version, memberIds = members });
        Assert.True(saved.Status == HttpStatusCode.OK, $"members: {saved.Status} {saved.Body}");
    }

    private async Task<int> VersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", id))!;

    protected Task GiveOwnRoleAsync(Person person, string name, params string[] permissions) =>
        GiveOwnRoleAsync(person, name, Organization.FacilityId, permissions);

    /// <summary>Makes an own role and gives it in place of the own roles before. The role of the app stays.</summary>
    protected async Task GiveOwnRoleAsync(Person person, string name, Guid? facility, params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(person);
        var profile = await Admin.PostAsync("role-profiles", new { name, permissions });
        Assert.True(profile.Status == HttpStatusCode.Created, $"own role: {profile.Status} {profile.Body}");
        var version = Convert.ToInt32(
            await Organization.ExecuteAsync("SELECT version FROM identity.memberships WHERE id = $1", person.Member),
            CultureInfo.InvariantCulture);
        var given = await Admin.PutAsync(
            $"members/{person.Member}/role-profiles",
            new { version, grants = new[] { new { profileId = profile.Id, facilityId = facility } } });
        Assert.True(given.Status == HttpStatusCode.OK, $"own role: {given.Status} {given.Body}");
    }

    protected sealed record Person(OrganizationClient Client, Guid Member, string Email);
}
