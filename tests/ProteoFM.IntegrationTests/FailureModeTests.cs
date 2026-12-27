using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class FailureModeTests(DatabaseFixture database) : DowntimeTestBase(database)
{
    [Fact]
    public async Task AnAdministratorKeepsTheFailureModesOfTheOrganization()
    {
        var mode = await AddFailureModeAsync("Bearing");

        var taken = await Admin.PostAsync("failure-modes", new { name = "Bearing" });
        var renamed = await Admin.PutAsync($"failure-modes/{mode}", new { version = 1, name = "Hot bearing" });
        var stale = await Admin.PutAsync($"failure-modes/{mode}", new { version = 1, name = "Seal" });
        var closed = await Admin.PostAsync($"failure-modes/{mode}/deactivate", new { version = renamed.Version });

        Assert.Equal((HttpStatusCode.Conflict, "downtime.failure_mode_taken"), taken.Refusal);
        Assert.Equal("Hot bearing", TextOf(renamed.Body, "name"));
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.False(closed.Body.GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task ATechnicianReadsThemAndChangesNothing()
    {
        await AddFailureModeAsync("Bearing");

        var read = await Technician.GetAsync("failure-modes");
        var refused = await Technician.PostAsync("failure-modes", new { name = "Seal" });

        Assert.Equal(HttpStatusCode.OK, read.Status);
        Assert.Contains("Bearing", read.Body.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(NotAllowed, refused.Refusal);
    }

    [Fact]
    public async Task AnotherOrganizationHasItsOwn()
    {
        var mode = await AddFailureModeAsync("Bearing");
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);

        var same = await stranger.PostAsync("failure-modes", new { name = "Bearing" });
        var foreign = await stranger.PutAsync($"failure-modes/{mode}", new { version = 1, name = "Seal" });

        Assert.Equal(HttpStatusCode.Created, same.Status);
        Assert.Equal(NoSuchRecord, foreign.Refusal);
        Assert.DoesNotContain(
            mode.ToString(), (await stranger.ReadAsync("failure-modes")).GetRawText(), StringComparison.Ordinal);
    }
}
