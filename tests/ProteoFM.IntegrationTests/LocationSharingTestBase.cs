using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Helpers for the decision of the organization about live positions.</summary>
public abstract class LocationSharingTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected const string Policy = "location-sharing-policy";
    protected const string Own = "profile/location-sharing";
    protected const int Sampling = 60;
    protected const int Retention = 24;

    protected static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    protected static object TermsOf(
        int number, int samplingSeconds = Sampling, int retentionHours = Retention, string audience = "Site") => new
        {
            number,
            purpose = "Send the nearest person.",
            audience,
            samplingSeconds,
            retentionHours,
        };

    /// <returns>The number of the new decision.</returns>
    protected async Task<int> PublishAsync(
        int samplingSeconds = Sampling, int retentionHours = Retention, string audience = "Site")
    {
        var published = await Admin.PutAsync(
            Policy, TermsOf(await PolicyNumberAsync(), samplingSeconds, retentionHours, audience));
        Assert.True(published.Status == HttpStatusCode.OK, $"policy: {published.Status} {published.Body}");
        return published.Body.GetProperty("number").GetInt32();
    }

    protected async Task<JsonElement> WithdrawAsync()
    {
        var withdrawn = await Admin.DeleteAsync($"{Policy}?number={await PolicyNumberAsync()}");
        Assert.True(withdrawn.Status == HttpStatusCode.OK, $"policy: {withdrawn.Status} {withdrawn.Body}");
        return withdrawn.Body;
    }

    /// <summary>A technician who works in a running shift and has started to share.</summary>
    protected async Task<Person> SharingPersonAsync(string name = "ada")
    {
        var person = await SignInAsync(name, Role.Technician);
        await StartAsync(person.Client, await AddRunningShiftAsync(person.Member));
        return person;
    }

    protected async Task<JsonElement> StartAsync(OrganizationClient person, Guid shift)
    {
        ArgumentNullException.ThrowIfNull(person);
        var started = await person.PostAsync($"{Own}/start", new { shiftId = shift, policyNumber = await PolicyNumberAsync() });
        Assert.True(started.Status == HttpStatusCode.OK, $"start: {started.Status} {started.Body}");
        return started.Body;
    }

    protected static async Task<JsonElement> TellAsync(OrganizationClient person, string action)
    {
        ArgumentNullException.ThrowIfNull(person);
        var answer = await person.PostAsync($"{Own}/{action}", new { });
        Assert.True(answer.Status == HttpStatusCode.OK, $"{action}: {answer.Status} {answer.Body}");
        return answer.Body;
    }

    /// <summary>Sends a position as the device does. Without a time it is measured now.</summary>
    protected Task<Answer> SendAsync(
        OrganizationClient person, DateTimeOffset? measuredAt = null, double accuracyMeters = 12)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync($"{Own}/points", new
        {
            latitude = 41.01,
            longitude = 28.97,
            accuracyMeters,
            measuredAt = measuredAt ?? Api.Clock.GetUtcNow(),
        });
    }

    protected async Task StoreAsync(
        OrganizationClient person, DateTimeOffset? measuredAt = null, double accuracyMeters = 12)
    {
        var sent = await SendAsync(person, measuredAt, accuracyMeters);
        Assert.True(sent.Status == HttpStatusCode.OK, $"point: {sent.Status} {sent.Body}");
        Assert.True(sent.Body.GetProperty("isStored").GetBoolean());
    }

    /// <summary>The rows of this organization in one of the tables of this area.</summary>
    protected async Task<long> CountAsync(string table) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM org.{table} WHERE tenant_id = $1", Organization.Id))!;

    protected async Task<int> PolicyNumberAsync() =>
        (await Admin.ReadAsync(Policy)).GetProperty("number").GetInt32();
}
