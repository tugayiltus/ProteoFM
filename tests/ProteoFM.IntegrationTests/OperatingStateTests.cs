using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The operating state says what the asset does. It is not the state of the work and not a downtime.</summary>
public sealed class OperatingStateTests(DatabaseFixture database) : DowntimeTestBase(database)
{
    [Fact]
    public async Task AStateKeepsItsStartItsSourceAndItsReason()
    {
        var since = Now.AddHours(-3);

        var changed = await ChangeStateAsync(new Dictionary<string, object?>
        {
            ["status"] = "Down",
            ["since"] = since,
            ["source"] = "Reported",
            ["reason"] = "The guard called.",
        });

        Assert.Equal("Down", TextOf(changed.Body, "operatingStatus"));
        Assert.Equal(
            since, changed.Body.GetProperty("operatingStatusSince").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        Assert.Equal("Reported", TextOf(changed.Body, "operatingStatusSource"));
        Assert.Equal("The guard called.", TextOf(changed.Body, "operatingStatusReason"));
    }

    [Fact]
    public async Task ANewStateDoesNotInheritTheDetailsOfTheOldOne()
    {
        await ChangeStateAsync(new Dictionary<string, object?>
        {
            ["status"] = "Down",
            ["since"] = Now.AddHours(-3),
            ["source"] = "Measured",
            ["reason"] = "No pressure.",
        });

        var running = await ChangeStateAsync(new Dictionary<string, object?> { ["status"] = "Running" });
        var since = running.Body.GetProperty("operatingStatusSince").GetDateTimeOffset();
        var nobodyFollows = await ChangeStateAsync(new Dictionary<string, object?> { ["status"] = "NotTracked" });

        Assert.Equal(Now, since, TimeSpan.FromMinutes(1));
        Assert.Equal(JsonValueKind.Null, running.Body.GetProperty("operatingStatusSource").ValueKind);
        Assert.Equal(JsonValueKind.Null, running.Body.GetProperty("operatingStatusReason").ValueKind);
        Assert.Equal(JsonValueKind.Null, nobodyFollows.Body.GetProperty("operatingStatusSince").ValueKind);
    }

    [Fact]
    public async Task AStateDoesNotBeginInTheFuture()
    {
        var refused = await SendStateAsync(new Dictionary<string, object?>
        {
            ["status"] = "Down",
            ["since"] = Now.AddHours(1),
        });

        Assert.Equal(["since"], refused.Fields);
    }

    /// <summary>Each of the three is recorded on its own. Nothing guesses one from another.</summary>
    [Fact]
    public async Task WorkAndDowntimesDoNotChangeTheState()
    {
        await ChangeStateAsync(new Dictionary<string, object?> { ["status"] = "Running" });

        await RecordAsync(Stop(Now.AddHours(-1)));
        var work = await AddWorkOnAsync(Pump, Member);
        await ActAsync(Technician, work, "start");

        Assert.Equal("Running", TextOf(await Planner.ReadAsync($"assets/{Pump}"), "operatingStatus"));

        await ChangeStateAsync(new Dictionary<string, object?> { ["status"] = "Down" });

        Assert.Equal("InProgress", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "status"));
        Assert.Single(ItemsOf(await Technician.ReadAsync(DowntimesOf(Pump))));
    }

    private async Task<Answer> ChangeStateAsync(Dictionary<string, object?> state)
    {
        var answer = await SendStateAsync(state);
        Assert.True(answer.Status == HttpStatusCode.OK, $"{answer.Status} {answer.Body}");
        return answer;
    }

    private async Task<Answer> SendStateAsync(Dictionary<string, object?> state)
    {
        var version = (await Planner.ReadAsync($"assets/{Pump}")).GetProperty("version").GetInt32();
        return await Planner.PostAsync(
            $"assets/{Pump}/operating-status", new Dictionary<string, object?>(state) { ["version"] = version });
    }
}
