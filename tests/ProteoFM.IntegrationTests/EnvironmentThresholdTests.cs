using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>New limits are a new version. They judge what is handed in from then on, and nothing before.</summary>
public sealed class EnvironmentThresholdTests(DatabaseFixture database) : EnvironmentTestBase(database)
{
    [Fact]
    public async Task APastResultKeepsTheVersionThatJudgedIt()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 100);
        await RecordAsync(id, 80);

        await LimitAsync(id, least: null, most: 50);
        await PassAsync(TimeSpan.FromDays(Week));
        await RecordAsync(id, 80, step: 1);

        var periods = await PeriodsAsync(id);
        Assert.Equal([("Within", 1), ("Outside", 2)], periods.Select(row =>
            (TextOf(row, "state"), row.GetProperty("thresholdNumber").GetInt32())));
        var counts = CountsOf(await ReadObligationAsync(id));
        Assert.Equal((1, 1), (Count(counts, "within"), Count(counts, "outside")));
        Assert.Single(await BreachesAsync(id));
    }

    [Fact]
    public async Task AValueWithoutLimitsIsNeverJudgedLater()
    {
        var id = await ObligationAsync();
        await RecordAsync(id, 80);

        await LimitAsync(id, least: null, most: 50);

        var period = (await PeriodsAsync(id))[0];
        Assert.Equal("Unjudged", TextOf(period, "state"));
        Assert.Equal(JsonValueKind.Null, period.GetProperty("thresholdNumber").ValueKind);
        Assert.Empty(await BreachesAsync(id));
    }

    [Theory]
    [InlineData(10, "Within")]
    [InlineData(9.99, "Outside")]
    [InlineData(50, "Within")]
    [InlineData(50.01, "Outside")]
    public async Task ALimitItselfIsStillWithin(double amount, string state)
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: 10, most: 50);

        await RecordAsync(id, (decimal)amount);

        Assert.Equal(state, (await StatesAsync(id))[0]);
    }

    [Fact]
    public async Task LimitsCountOnlyAfterAnotherPersonApprovedThem()
    {
        var id = await ObligationAsync();
        var draft = NewestLimits((await WriteLimitsAsync(Approver.Client, id, null, 50)).Body);
        (HttpStatusCode, string) own = (HttpStatusCode.Conflict, "environment.own_limits");
        (HttpStatusCode, string) decided = (HttpStatusCode.Conflict, "environment.already_decided");

        Assert.Equal(Forbidden, (await DecideAsync(Planner.Client, id, draft, "approve")).Refusal);
        Assert.Equal(own, (await DecideAsync(Approver.Client, id, draft, "approve")).Refusal);
        Assert.Equal(own, (await DecideAsync(Approver.Client, id, draft, "refuse")).Refusal);
        await RecordAsync(id, 80);
        Assert.Equal("Unjudged", (await StatesAsync(id))[0]);

        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(Admin, id, draft, "approve")).Status);
        Assert.Equal(decided, (await DecideAsync(Admin, id, draft, "refuse")).Refusal);
    }

    /// <summary>An own role decides with the permission alone. Planning is not enough.</summary>
    [Fact]
    public async Task AnOwnRoleDecidesOnLimitsOnlyWithThePermission()
    {
        var clerk = await SignInAsync("clerk", Role.Requester);
        string[] planning = [nameof(Permission.ViewWorkOrders), nameof(Permission.ManageWorkOrders)];
        var id = await ObligationAsync();
        var draft = NewestLimits((await WriteLimitsAsync(Planner.Client, id, null, 50)).Body);

        await GiveOwnRoleAsync(clerk, "Planning", planning);
        Assert.Equal(Forbidden, (await DecideAsync(clerk.Client, id, draft, "approve")).Refusal);

        await GiveOwnRoleAsync(clerk, "Limits", [.. planning, nameof(Permission.ApproveEnvironmentLimits)]);
        Assert.Equal(HttpStatusCode.OK, (await DecideAsync(clerk.Client, id, draft, "approve")).Status);
    }

    [Fact]
    public async Task OneDraftWaitsAndARefusedOneJudgesNothing()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 100);
        var draft = NewestLimits((await WriteLimitsAsync(Planner.Client, id, null, 50)).Body);
        Assert.Equal(
            (HttpStatusCode.Conflict, "environment.draft_waits"),
            (await WriteLimitsAsync(Planner.Client, id, null, 60)).Refusal);

        var refused = await DecideAsync(Approver.Client, id, draft, "refuse");

        Assert.Equal(HttpStatusCode.OK, refused.Status);
        var versions = refused.Body.GetProperty("thresholds").EnumerateArray().ToList();
        Assert.Equal(["Refused", "Approved"], versions.Select(row => TextOf(row, "state")));
        Assert.Equal([false, true], versions.Select(row => row.GetProperty("isCurrent").GetBoolean()));
        Assert.Equal("Too wide.", TextOf(versions[0], "refusalReason"));
        await RecordAsync(id, 80);
        Assert.Equal("Within", (await StatesAsync(id))[0]);
    }

    [Fact]
    public async Task ARepeatedRequestWritesOneVersion()
    {
        var id = await ObligationAsync();
        var key = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.OK, (await WriteLimitsAsync(Planner.Client, id, null, 50, key)).Status);
        Assert.Equal(Replayed, (await WriteLimitsAsync(Planner.Client, id, null, 50, key)).Refusal);

        Assert.Equal(1, (await ReadObligationAsync(id)).GetProperty("thresholds").GetArrayLength());
    }

    [Fact]
    public async Task LimitsNeedANumberAndTheRightOrder()
    {
        var id = await ObligationAsync();

        Assert.Equal(["least"], (await WriteLimitsAsync(Planner.Client, id, null, null)).Fields);
        Assert.Equal(["most"], (await WriteLimitsAsync(Planner.Client, id, 5, 4)).Fields);
        Assert.Equal(Forbidden, (await WriteLimitsAsync(Technician.Client, id, null, 50)).Refusal);
    }

    /// <summary>Also a program that goes past the services cannot change what was decided or measured.</summary>
    [Theory]
    [InlineData("UPDATE org.environment_thresholds SET most = 1")]
    [InlineData("DELETE FROM org.environment_thresholds")]
    [InlineData("DELETE FROM org.environment_periods")]
    [InlineData("UPDATE org.environment_breaches SET kind = 'Late'")]
    [InlineData("DELETE FROM org.environment_breaches")]
    [InlineData("UPDATE org.environment_documents SET valid_until = '2099-01-01'")]
    public async Task TheDatabaseKeepsTheHistory(string sql)
    {
        await using var connection = new NpgsqlConnection(Database.ApiConnection);
        await connection.OpenAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);

        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Token));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }
}
