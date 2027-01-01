using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The time of the repairs beside the time that was promised for them.</summary>
[Collection(nameof(RunsAlone))]
public sealed class RepairTargetTests(DatabaseFixture database) : SlaTestBase(database)
{
    [Fact]
    public async Task WithoutDataNoTargetIsReached()
    {
        var target = await TargetAsync();
        Assert.Equal("NoData", target.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, target.GetProperty("actualHours").ValueKind);
        Assert.Equal(JsonValueKind.Null, target.GetProperty("targetHours").ValueKind);

        // Finished work without a promise is no data either.
        await FinishAsync(TimeSpan.FromMinutes(30));
        target = await TargetAsync();
        Assert.Equal("NoData", target.GetProperty("state").GetString());
        Assert.Equal(0, target.GetProperty("count").GetInt32());
    }

    [Theory]
    [InlineData(1, "Reached")]
    [InlineData(3, "Missed")]
    public async Task ARepairIsComparedWithItsPromise(int hours, string state)
    {
        await PublishAsync(resolution: 120);

        await FinishAsync(TimeSpan.FromHours(hours));

        var target = await TargetAsync();
        Assert.Equal(state, target.GetProperty("state").GetString());
        Assert.Equal(hours, target.GetProperty("actualHours").GetDouble(), 1);
        Assert.Equal(2, target.GetProperty("targetHours").GetDouble(), 1);
        Assert.Equal(1, target.GetProperty("count").GetInt32());
    }

    private async Task FinishAsync(TimeSpan duration)
    {
        var id = await CreateAsync(Member);
        Api.Clock.Advance(duration);
        await DeliverAsync(id);
        await MoveAsync(Admin, id, "close", version => new { version });
    }

    private async Task<JsonElement> TargetAsync() =>
        (await Admin.ReadAsync("dashboard/overview")).GetProperty("repairTarget");
}
