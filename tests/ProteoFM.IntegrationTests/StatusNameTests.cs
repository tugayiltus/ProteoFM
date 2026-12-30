using System.Net;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The own names of states (ADR-0065). They are texts: the clock of a promise, the steps and the rules for closing stay with
/// the state itself.
/// </summary>
public sealed class StatusNameTests(DatabaseFixture database) : SlaTestBase(database)
{
    private const string Names = "status-names";

    /// <summary>The middle of the card: an own state changes neither the service level nor the closing condition.</summary>
    [Fact]
    public async Task AnOwnNameChangesNeitherThePromiseNorTheClosing()
    {
        await PublishAsync();
        var plain = await CreateAsync(Member);
        var named = await CreateAsync(Member);
        var before = await ClockAsync(named);
        await NameAsync("InProgress", "Closed");
        await NameAsync("OnHold", "Running");
        await NameAsync("Closed", "In progress");
        Assert.Equal(before, await ClockAsync(named));

        // Both ways are the same, step by step, although the names say the opposite. The clock stands still, and one person
        // has one running timer, so one piece of work follows the other.
        Assert.Equal(await WalkAsync(plain), await WalkAsync(named));
    }

    /// <summary>Takes a piece of work to the check of its result. Answers the promise after each step.</summary>
    private async Task<(string Started, string Submitted)> WalkAsync(Guid id)
    {
        Assert.Equal((HttpStatusCode.Conflict, "work_order.wrong_status"), Of(await CloseAsync(id)));
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(Technician, id, "start", version => new { version })).Status);
        Assert.Equal((HttpStatusCode.Conflict, "work_order.wrong_status"), Of(await CloseAsync(id)));
        Assert.Equal("InProgress", (await ReadAsync(id)).GetProperty("status").GetString());
        var started = await ClockAsync(id);
        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(
            Technician, id, "submit", version => new { version, solution = "New seal." })).Status);
        Assert.Equal("PendingReview", (await ReadAsync(id)).GetProperty("status").GetString());
        return (started, await ClockAsync(id));
    }

    [Fact]
    public async Task TheExportAndTheFilterKeepTheState()
    {
        var id = await CreateAsync();
        var before = await ExportAsync();
        await NameAsync("Open", "Fresh");

        Assert.Equal(before, await ExportAsync());
        Assert.DoesNotContain("Fresh", (await ReadAsync(id)).ToString(), StringComparison.Ordinal);
        Assert.Equal(1, (await Admin.ReadAsync("work-orders?status=Open")).GetProperty("total").GetInt32());
        Assert.NotEqual(HttpStatusCode.OK, (await Admin.GetAsync("work-orders?status=Fresh")).Status);
    }

    [Fact]
    public async Task EveryMemberReadsTheNamesAndOnlyAnAdministratorChangesThem()
    {
        await NameAsync("Open", "Fresh");
        var row = Assert.Single((await Technician.ReadAsync(Names)).EnumerateArray());
        Assert.Equal("Open", row.GetProperty("status").GetString());
        Assert.Equal("Fresh", row.GetProperty("names").GetProperty("en").GetString());
        // The pages get them with the account, before they show the first state.
        var account = await Technician.ReadAsync("../../me");
        Assert.Equal(row.ToString(), Assert.Single(account.GetProperty("statusNames").EnumerateArray()).ToString());
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"),
            (await Technician.PutAsync($"{Names}/Open", Body("Mine"))).Refusal);

        // Without a name the app speaks again.
        Assert.Equal(HttpStatusCode.OK, (await Admin.PutAsync($"{Names}/Open", new { names = new { } })).Status);
        Assert.Empty((await Technician.ReadAsync(Names)).EnumerateArray());
    }

    [Fact]
    public async Task ANameBelongsToOneStateAndAKnownLanguage()
    {
        await NameAsync("Open", "Fresh");
        Assert.Equal(
            (HttpStatusCode.Conflict, "status_name.taken"), (await Admin.PutAsync($"{Names}/Closed", Body("Fresh"))).Refusal);
        Assert.Equal(["names.en"], (await Admin.PutAsync($"{Names}/Closed", Body(new string('x', 41)))).Fields);
        Assert.Equal(["names.xx"], (await Admin.PutAsync($"{Names}/Closed", new { names = new { xx = "N" } })).Fields);
        Assert.NotEqual(HttpStatusCode.OK, (await Admin.PutAsync($"{Names}/Fresh", Body("N"))).Status);

        // The same name again is no conflict with itself.
        await NameAsync("Open", "Fresh");
    }

    private static object Body(string name) => new { names = new { en = name } };

    private async Task NameAsync(string status, string name)
    {
        var saved = await Admin.PutAsync($"{Names}/{status}", Body(name));
        Assert.True(saved.Status == HttpStatusCode.OK, $"{saved.Status} {saved.Body}");
    }

    private Task<Answer> CloseAsync(Guid id) => MoveAsync(Admin, id, "close", version => new { version });

    /// <summary>What the promise says. Both pieces of work were made at the same frozen time.</summary>
    private async Task<string> ClockAsync(Guid id)
    {
        var row = await ReadAsync(id);
        Assert.True(row.TryGetProperty("sla", out var clock), row.ToString());
        return JsonSerializer.Serialize(clock);
    }

    private async Task<string> ExportAsync() =>
        Encoding.UTF8.GetString(await Admin.ReadBytesAsync("reports/work-orders/export?format=Csv"));
}
