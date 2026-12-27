using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What people without the right to handle incidents can find out about one: nothing.</summary>
public sealed class IncidentAccessTests(DatabaseFixture database, StorageFixture storage)
    : SecurityTestBase(database), IClassFixture<StorageFixture>
{
    private const string FileName = "yelbrin.jpg";

    /// <summary>The words of the incident. No answer to a stranger has one of them.</summary>
    private static readonly string[] Words = ["Quexal", "Zorvane", "Wimbrel", "yelbrin"];

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    [Theory]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task WithoutTheRightNothingShowsTheIncident(Role role)
    {
        var stranger = await SignInAsync("stranger", role);
        var (incident, file, handover) = await FilledAsync();
        using var browser = await Api.SignInAsync(Organization, stranger.Email);

        foreach (var path in Closed(incident, handover))
        {
            Assert.Equal(Forbidden, (await stranger.Client.GetAsync(path)).Refusal);
        }

        Assert.Equal(NotFound, (await stranger.Client.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await stranger.Client.GetAsync($"files/{file}/thumbnail")).Refusal);
        await AssertSilentAsync(browser, incident, file);
        Assert.Equal(Forbidden, (await RespondAsync(stranger, incident)).Refusal);
        Assert.Equal(Forbidden, (await AddFileAsync(stranger, incident)).Refusal);
    }

    /// <summary>The right counts at its own site. Elsewhere the incident does not exist.</summary>
    [Fact]
    public async Task AGuardOfAnotherSiteFindsNothing()
    {
        var other = await SignInAsync("other", Role.Technician);
        await Organization.GrantAsync(other.Member, await Admin.AddFacilityAsync("OTHER"), Role.SecurityGuard);
        var (incident, file, handover) = await FilledAsync();
        using var browser = await Api.SignInAsync(Organization, other.Email);

        foreach (var path in new[] { Incidents, Handovers })
        {
            Assert.Equal(0, (await other.Client.ReadAsync(path)).GetProperty("total").GetInt32());
        }

        Assert.Equal(NotFound, (await other.Client.GetAsync($"{Incidents}/{incident}")).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"{Handovers}/{handover}")).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await RespondAsync(other, incident)).Refusal);
        await AssertSilentAsync(browser, incident, file);
    }

    /// <summary>The log of the organization names the record and never its words, whoever reads it later.</summary>
    [Fact]
    public async Task TheLogKeepsNoWordOfTheIncident()
    {
        await FilledAsync();

        foreach (var word in Words)
        {
            Assert.Equal(0L, await Organization.ExecuteAsync(
                "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND details::text ILIKE '%' || $2 || '%'",
                Organization.Id, word));
            Assert.Equal(0L, await Organization.ExecuteAsync(
                "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND payload::text ILIKE '%' || $2 || '%'",
                Organization.Id, word));
        }
    }

    [Fact]
    public async Task TheRightEndsWithTheRole()
    {
        var (incident, file, _) = await FilledAsync();
        await Organization.ExecuteAsync("DELETE FROM identity.role_assignments WHERE membership_id = $1", Relief.Member);
        await Organization.GrantAsync(Relief.Member, Organization.FacilityId, Role.FacilityAdmin);

        Assert.Equal(Forbidden, (await Relief.Client.GetAsync($"{Incidents}/{incident}")).Refusal);
        Assert.Equal(NotFound, (await Relief.Client.GetAsync($"files/{file}/content")).Refusal);
    }

    private static string[] Closed(Guid incident, Guid handover) =>
        [Incidents, $"{Incidents}/{incident}", Handovers, $"{Handovers}/{handover}", "reports/incidents"];

    /// <summary>An incident with an answer, a photo and a waiting handover, all with words of their own.</summary>
    private async Task<(Guid Incident, Guid File, Guid Handover)> FilledAsync()
    {
        var incident = IdOf(await RecordAsync());
        await RespondAsync(Guard, incident, "Wimbrel tape around the place.");
        var added = await AddFileAsync(Guard, incident, FileName);
        Assert.True(added.Status == HttpStatusCode.Created, $"file: {added.Status} {added.Body}");
        await Organization.PassFilesAsync();
        var handover = await OfferAsync(Guard, Relief, "Wimbrel tape is in the drawer.");
        Assert.Equal(HttpStatusCode.Created, handover.Status);
        var file = Assert.Single(added.Body.GetProperty("files").EnumerateArray()).GetProperty("file");
        return (incident, IdOf(file), handover.Id);
    }

    /// <summary>Searches, lists, files, exports, notices, activities, histories and counts.</summary>
    private async Task AssertSilentAsync(BrowserClient browser, Guid incident, Guid file)
    {
        var facility = Organization.FacilityId;
        string[] paths =
        [
            .. Words.SelectMany(word => new[]
            {
                $"work-orders?search={word}", $"requests/mine?search={word}", $"assets?search={word}",
                $"locations/lookup?search={word}", $"members?search={word}",
            }),
            "work-orders", "work-orders/summary", "work-orders/export", "reports/work-orders", "reports/work-orders/export",
            "reports/patrols", "reports/inspections/weekly", "activities", "dashboard", "dashboard/overview", "notifications",
            "notifications/unread-count", "inspections", "inspection-rounds", "findings", "security/patrols",
            $"locations/{facility}/files", $"locations/{facility}/history", $"locations/{facility}/center",
        ];
        foreach (var path in paths)
        {
            using var response = await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/{path}");
            var text = await response.Content.ReadAsStringAsync(Token);

            Assert.True(response.StatusCode < HttpStatusCode.InternalServerError, $"{path}: {response.StatusCode}");
            Assert.DoesNotContain(Words, word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(incident.ToString(), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(file.ToString(), text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
