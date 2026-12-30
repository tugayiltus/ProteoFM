using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class TimeEntryTests(DatabaseFixture database) : CostTestBase(database)
{
    private static readonly (HttpStatusCode, string) Overlap = Refused("work_order.time_overlap");

    [Fact]
    public async Task AnHourAndAHalfAtThreeHundredIsFourHundredFifty()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        await SucceedAsync(TryTimeAsync(work, 90, 0, "Travel"), HttpStatusCode.Created);

        var entry = await ManualAsync(Admin, work);
        Assert.Equal("Travel", TextOf(entry, "activity"));
        Assert.Equal(90, entry.GetProperty("minutes").GetInt32());
        var cost = entry.GetProperty("cost");
        Assert.Equal((300m, 450m), (NumberOf(cost, "hourlyRate"), NumberOf(cost, "total")));
        Assert.Equal((Lira, "2020-01-01"), (TextOf(cost, "currency"), TextOf(cost, "rateStartsOn")));

        // A later version of the rate does not touch what is counted.
        await AddRateAsync(900);
        Assert.Equal(cost.GetRawText(), (await ManualAsync(Admin, work)).GetProperty("cost").GetRawText());
    }

    [Theory]
    [InlineData(Role.Technician)]
    [InlineData(Role.Planner)]
    public async Task WhoMayNotReadTheRateSeesOnlyTheTime(Role role)
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        await SucceedAsync(TryTimeAsync(work, 90, 0), HttpStatusCode.Created);

        var person = role == Role.Technician ? Technician : (await SignInAsync("reader", role)).Client;
        var entry = await ManualAsync(person, work);

        Assert.Equal((90, "Work"), (entry.GetProperty("minutes").GetInt32(), TextOf(entry, "activity")));
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("cost").ValueKind);
    }

    [Fact]
    public async Task TimeThatTheTimerMeasuresIsNotWrittenTwice()
    {
        await AddRateAsync(300);
        var work = await StartWorkAsync(Machine);
        Api.Clock.Advance(TimeSpan.FromMinutes(30));

        // It reaches into the running timer.
        Assert.Equal(Overlap, (await TryTimeAsync(work, 60, 0)).Refusal);
        // It ends when the timer began.
        await SucceedAsync(TryTimeAsync(work, 60, 30), HttpStatusCode.Created);

        await SucceedAsync(Technician.PostAsync(
            $"work-orders/{work}/hold",
            new { version = await VersionOfAsync("work_orders", work), reason = "Parts" }));
        await ActAsync(Technician, work, "resume");
        Assert.Equal(Overlap, (await TryTimeAsync(work, 10, 5)).Refusal);

        Assert.Equal(450, (await SumAsync(Admin, $"?workOrderId={work}")).Labour);
    }

    private Task<Answer> TryTimeAsync(Guid work, int minutes, int endedAgo, string? activity = null)
    {
        var endedAt = Api.Clock.GetUtcNow().AddMinutes(-endedAgo);
        return Technician.PostAsync(
            $"work-orders/{work}/time-entries",
            new { startedAt = endedAt.AddMinutes(-minutes), endedAt, note = "Way there.", activity });
    }

    private static async Task<JsonElement> ManualAsync(OrganizationClient person, Guid work) =>
        ItemsOf(await person.ReadAsync($"work-orders/{work}/time-entries")).Single(row => TextOf(row, "kind") == "Manual");
}
