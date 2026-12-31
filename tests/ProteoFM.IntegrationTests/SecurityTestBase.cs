using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.IntegrationTests;

/// <summary>Two guards, their supervisor, and helpers for incidents and handovers.</summary>
public abstract class SecurityTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected const string Incidents = "security/incidents";
    protected const string Handovers = "security/handovers";
    protected const string Visitors = "security/visitors";

    /// <summary>Words that must not appear anywhere outside the incident.</summary>
    protected const string Title = "Quexal window broken";

    protected const string Description = "Zorvane glass lies on the floor.";

    protected static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    protected static readonly (HttpStatusCode, string) WrongIncidentState =
        (HttpStatusCode.Conflict, "incident.wrong_state");

    protected Person Guard { get; private set; } = null!;

    protected Person Relief { get; private set; } = null!;

    /// <summary>A guard who also plans the work of the site.</summary>
    protected Person Supervisor { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Guard = await SignInAsync("guard", Role.SecurityGuard);
        Relief = await SignInAsync("relief", Role.SecurityGuard);
        Supervisor = await SignInAsync("supervisor", Role.SecurityGuard);
        await Organization.GrantAsync(Supervisor.Member, Organization.FacilityId, Role.Planner);
    }

    protected async Task<Guid> UserOfAsync(Person person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return (Guid)(await Organization.ExecuteAsync(
            "SELECT user_id FROM identity.memberships WHERE id = $1", person.Member))!;
    }

    protected async Task<JsonElement> RecordAsync(Person? person = null, string severity = "High")
    {
        var recorded = await (person ?? Guard).Client.PostAsync(Incidents, new
        {
            facilityId = Organization.FacilityId,
            severity,
            title = Title,
            description = Description,
        });
        Assert.True(recorded.Status == HttpStatusCode.Created, $"incident: {recorded.Status} {recorded.Body}");
        return recorded.Body;
    }

    protected static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    protected static string? StateOf(JsonElement details) => TextOf(details.GetProperty("item"), "state");

    protected static IReadOnlyList<string?> KindsOf(JsonElement incident) =>
        [.. incident.GetProperty("entries").EnumerateArray().Select(entry => TextOf(entry, "kind"))];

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

    protected static Task<Answer> RespondAsync(Person person, Guid incident, string text = "I am on my way.")
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.Client.PostAsync($"{Incidents}/{incident}/respond", new { text });
    }

    protected static Task<Answer> ResolveAsync(Person person, Guid incident)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.Client.PostAsync($"{Incidents}/{incident}/resolve", new { text = "The window is closed with wood." });
    }

    protected static async Task<Answer> ReviewAsync(Person person, Guid incident, bool isAccepted, string? text = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        var version = (await person.Client.ReadAsync($"{Incidents}/{incident}")).GetProperty("version").GetInt32();
        return await person.Client.PostAsync($"{Incidents}/{incident}/review", new { version, isAccepted, text });
    }

    protected static async Task<Answer> AddFileAsync(Person person, Guid incident, string name = "window.jpg")
    {
        ArgumentNullException.ThrowIfNull(person);
        using var body = new ByteArrayContent(TestImages.Photo());
        body.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return await person.Client.PostAsync($"{Incidents}/{incident}/files?name={name}", body);
    }

    protected async Task<Answer> OfferAsync(Person from, Person to, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(from);
        return await from.Client.PostAsync(
            Handovers, new { facilityId = Organization.FacilityId, shift = "Night", toUserId = await UserOfAsync(to), note });
    }

    protected static Task<Answer> AcceptAsync(Person person, Guid handover, params Guid[] incidentIds)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.Client.PostAsync($"{Handovers}/{handover}/accept", new { incidentIds });
    }

    protected ServiceProvider CreateWorker(IReadOnlyDictionary<string, string?>? more = null) => new ServiceCollection()
        .AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(more).Build())
        .AddLogging()
        .AddSingleton<TimeProvider>(Api.Clock)
        .AddProteoModules()
        .AddFileStorage()
        .AddOutboxProcessing()
        .AddDueSweep()
        .BuildServiceProvider(validateScopes: true);

    protected static async Task DeliverAsync(ServiceProvider worker)
    {
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }
}
