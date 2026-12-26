using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class GuestSampleTests(DatabaseFixture database) : GuestTestBase(database)
{
    protected override IReadOnlyDictionary<string, string?> Settings => TrialTestBase.TrialSettings;

    [Fact]
    public async Task ASampleLocationWithALinkForGuestsStaysAndIsNamed()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        var added = await Admin.PostAsync("samples", new { });
        Assert.Equal(HttpStatusCode.OK, added.Status);
        var facility = added.Body.GetProperty("facilityId").GetGuid();
        var building = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.locations WHERE tenant_id = $1 AND sample_set_id IS NOT NULL AND kind = 'Building'",
            Organization.Id))!;
        var link = await OpenLinkAsync(building, facility: facility);

        var removal = await Admin.DeleteAsync("samples");

        // The site stays too, because the building is in it. Everything else is gone.
        Assert.Equal(HttpStatusCode.OK, removal.Status);
        Assert.Equal(
            [("Location", building), ("Facility", facility)],
            removal.Body.GetProperty("kept").EnumerateArray()
                .Select(item => (TextOf(item, "kind"), item.GetProperty("id").GetGuid())));
        Assert.All(
            removal.Body.GetProperty("kept").EnumerateArray(),
            item => Assert.False(string.IsNullOrWhiteSpace(TextOf(item, "name"))));
        Assert.Equal(HttpStatusCode.OK, (await PreviewAsync(link.Code)).Status);
    }
}
