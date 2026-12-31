using System.Net;
using System.Net.Http.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>An outside system for people that says when a member is away (ADR-0081).</summary>
internal static class OutsideStaff
{
    private const string Source = "staff";
    private const string Number = "P-100";
    private static readonly string[] Scopes = ["SendPeople"];

    /// <summary>Connects the system, matches the member with a number and sends one period.</summary>
    public static async Task SayAwayAsync(
        ApiHost api, TestOrganization organization, OrganizationClient admin, Guid member, DateTimeOffset startsAt,
        DateTimeOffset endsAt)
    {
        var connected = await admin.PostAsync("integrations/connectors", new
        {
            name = "Staff",
            sourceSystem = Source,
            scopes = Scopes,
            facilityIds = new[] { organization.FacilityId },
            validDays = 30,
        });
        Assert.True(connected.Status == HttpStatusCode.Created, $"connector: {connected.Status}");
        var matched = await admin.PostAsync(
            "integrations/people", new { sourceSystem = Source, outsideId = Number, membershipId = member });
        Assert.True(matched.Status == HttpStatusCode.Created, $"match: {matched.Status} {matched.Body}");

        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/integrations/events")
        {
            Content = JsonContent.Create(new
            {
                kind = "Availability",
                key = "A-1",
                version = 1,
                facilityId = organization.FacilityId,
                availability = new { person = Number, startsAt, endsAt, state = "Away" },
            }),
        };
        request.Headers.Add("X-Integration-Key", connected.Body.GetProperty("key").GetString());
        var sent = await OrganizationClient.AnswerAsync(client.SendAsync(request, TestContext.Current.CancellationToken));
        Assert.True(
            sent.Status == HttpStatusCode.OK && sent.Body.GetProperty("state").GetString() == "Applied",
            $"entry: {sent.Status} {sent.Body}");
    }
}
