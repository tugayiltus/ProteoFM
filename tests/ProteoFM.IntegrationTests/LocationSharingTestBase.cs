using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Helpers for the decision of the organization about live positions.</summary>
public abstract class LocationSharingTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected const string Policy = "location-sharing-policy";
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

    /// <summary>The rows of this organization in one of the tables of this area.</summary>
    protected async Task<long> CountAsync(string table) => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM org.{table} WHERE tenant_id = $1", Organization.Id))!;

    private async Task<int> PolicyNumberAsync() =>
        (await Admin.ReadAsync(Policy)).GetProperty("number").GetInt32();
}
