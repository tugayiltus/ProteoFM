using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>An outside system that knows our technician under a number of its own (A27, ADR-0081).</summary>
public abstract class OutsidePeopleTestBase(DatabaseFixture database) : PlanningTestBase(database)
{
    protected const string People = "integrations/people";
    protected const string Conflicts = "outside-people/conflicts";
    protected const string Source = "staff";
    protected const string Number = "P-100";
    private const string Connectors = "integrations/connectors";
    private const string Inbox = "/api/v1/integrations/events";
    private const string KeyHeader = "X-Integration-Key";

    protected async Task<string> ConnectAsync(string source = Source, string scope = "SendPeople", params Guid[] sites)
    {
        var issued = await Admin.PostAsync(Connectors, new
        {
            name = $"System {source}",
            sourceSystem = source,
            scopes = new[] { scope },
            facilityIds = sites is { Length: > 0 } ? sites : [Organization.FacilityId],
            validDays = 30,
        });
        Assert.True(issued.Status == HttpStatusCode.Created, $"connector: {issued.Status}");
        return TextOf(issued.Body, "key")!;
    }

    protected async Task<Answer> MatchAsync(Guid? member = null, string number = Number, string source = Source)
    {
        var matched = await TryMatchAsync(member, number, source);
        Assert.True(matched.Status == HttpStatusCode.Created, $"match: {matched.Status} {matched.Body}");
        return matched;
    }

    protected Task<Answer> TryMatchAsync(Guid? member = null, string number = Number, string source = Source) =>
        Admin.PostAsync(People, new { sourceSystem = source, outsideId = number, membershipId = member ?? Member });

    /// <summary>A connection with the technician behind its number.</summary>
    protected async Task<string> ConnectWithPersonAsync()
    {
        var key = await ConnectAsync();
        await MatchAsync();
        return key;
    }

    /// <summary>Calls the interface for outside systems without cookies.</summary>
    protected async Task<Answer> SendAsync(string key, object entry)
    {
        using var client = Api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, Inbox) { Content = JsonContent.Create(entry) };
        request.Headers.Add(KeyHeader, key);
        return await OrganizationClient.AnswerAsync(client.SendAsync(request, Token));
    }

    protected object PeriodOf(
        DateTimeOffset startsAt, DateTimeOffset endsAt, string state = "Away", string record = "A-1", long version = 1,
        string person = Number, Guid? site = null) => new
        {
            kind = "Availability",
            key = record,
            version,
            facilityId = site ?? Organization.FacilityId,
            availability = new { person, startsAt, endsAt, state },
        };

    /// <summary>A whole day in UTC.</summary>
    protected object DayOf(DateOnly day, string state = "Away", string record = "A-1", long version = 1) =>
        PeriodOf(At(day, 0), At(day.AddDays(1), 0), state, record, version);

    protected object ProofOf(
        DateOnly validFrom, DateOnly? validUntil, string record = "C-1", long version = 1, bool isWithdrawn = false,
        string skill = "High voltage", string person = Number) => new
        {
            kind = "Certificate",
            key = record,
            version,
            facilityId = Organization.FacilityId,
            certificate = new { person, skill, validFrom, validUntil, isWithdrawn },
        };

    protected async Task<JsonElement> ApplyAsync(string key, object entry)
    {
        var answer = await SendAsync(key, entry);
        Assert.True(
            answer.Status == HttpStatusCode.OK && TextOf(answer.Body, "state") == "Applied",
            $"entry: {answer.Status} {answer.Body}");
        return answer.Body;
    }

    protected async Task<IReadOnlyList<JsonElement>> ConflictsAsync(string filter = "", OrganizationClient? planner = null) =>
        ItemsOf(await (planner ?? Planner).ReadAsync(Conflicts + filter));

    protected static Task<Answer> DecideAsync(OrganizationClient planner, JsonElement conflict, bool isAccepted)
    {
        ArgumentNullException.ThrowIfNull(planner);
        return planner.PostAsync(
            $"{Conflicts}/{conflict.GetProperty("id").GetGuid()}/decide",
            new { version = conflict.GetProperty("version").GetInt32(), isAccepted });
    }

    protected async Task<JsonElement> DecidedAsync(bool isAccepted)
    {
        var decided = await DecideAsync(Planner, Assert.Single(await ConflictsAsync()), isAccepted);
        Assert.True(decided.Status == HttpStatusCode.OK, $"decision: {decided.Status} {decided.Body}");
        return decided.Body;
    }
}
