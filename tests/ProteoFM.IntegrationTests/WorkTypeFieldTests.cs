using System.Net;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// The limit by work type in the schedule, the calls and the visits (ADR-0054). <see cref="WorkTypeGrantTests"/> walks
/// through the other readers.
/// </summary>
public sealed class WorkTypeFieldTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private const string Hidden = "Lamp is dark";
    private const string Limited = "limited";
    private const string OtherType = "calibration";

    private Person planner = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        planner = await SignInAsync(Limited, Role.Planner);
        await AddDayShiftAsync(Member);
    }

    [Fact]
    public async Task ALimitedPlannerSeesOnlyThatThePersonIsBusy()
    {
        var waiting = await AddWorkAsync();
        var call = await TakeCallAsync(Telephone with { Point = Gate });
        var planned = await PlanVisitAsync(call);
        var booking = planned.Body.GetProperty("bookingId").GetGuid();
        var visit = await ArriveAsync(planned, PositionNow());
        string[] addresses =
        [
            $"service-calls/{call}", $"visits/{visit.Id}", $"work-orders/{call}/visits", $"work-orders/{call}/handovers",
            $"bookings/{booking}",
        ];

        // The same addresses name the work before the limit. Otherwise an empty answer would prove nothing.
        foreach (var address in addresses)
        {
            Assert.Equal((address, HttpStatusCode.OK), (address, (await planner.Client.GetAsync(address)).Status));
        }

        Assert.Equal([call], await ListedAsync(planner.Client));
        Assert.Equal([waiting], await PoolAsync());
        Assert.Equal(call, WorkOf(BookingIn(await CapacityAsync())));
        Assert.Single((await ReadDayAsync(Today, person: planner.Client)).GetProperty("visits").EnumerateArray());
        Assert.Contains(Hidden, await ExportAsync(), StringComparison.Ordinal);

        await LimitToAsync(planner.Member, OtherType);

        foreach (var address in addresses.Append($"work-orders/{call}/visit-candidates"))
        {
            Assert.Equal((address, NotFound), (address, (await planner.Client.GetAsync(address)).Refusal));
        }

        Assert.Empty(await ListedAsync(planner.Client));
        Assert.Empty(await PoolAsync());
        Assert.DoesNotContain(Hidden, await ExportAsync(), StringComparison.Ordinal);
        var capacity = await CapacityAsync();
        Assert.Equal(At(Today, Noon), BookingIn(capacity).GetProperty("startsAt").GetDateTimeOffset());
        Assert.True(IsEmpty(BookingIn(capacity), "work"));
        AssertSilent(capacity, call);
        var day = await ReadDayAsync(Today, person: planner.Client);
        Assert.Empty(day.GetProperty("visits").EnumerateArray());
        Assert.All(day.GetProperty("people").EnumerateArray(), row =>
        {
            Assert.True(IsEmpty(row, "lastPosition"));
            Assert.True(IsEmpty(row, "workingOn"));
        });
        AssertSilent(day, call);

        Assert.Equal(NotFound, (await TryCloseAsync(planner.Client, visit)).Refusal);
        Assert.Equal(NotFound, (await TryPlanAsync(waiting, person: planner.Client, version: 1)).Refusal);
        Assert.Equal(
            NotFound, (await planner.Client.PostAsync($"bookings/{booking}/release", new { version = 1 })).Refusal);
    }

    [Fact]
    public async Task NobodyTakesACallOutsideTheirLimitOrGetsOne()
    {
        var call = await TakeCallAsync(Telephone);
        await LimitToAsync(planner.Member, OtherType);
        await LimitToAsync(Member, OtherType);

        Assert.Equal(
            (HttpStatusCode.Forbidden, "work_type_grant.not_allowed"),
            (await TryCallAsync(Telephone, planner.Client)).Refusal);
        Assert.Equal(1, await CountAsync("org.service_calls"));
        Assert.Equal(Refused("schedule.no_permission"), (await TryPlanAsync(call)).Refusal);
        Assert.Empty((await Admin.ReadAsync($"work-orders/{call}/visit-candidates")).EnumerateArray());
        Assert.Equal(0, await CountAsync("org.visits"));
    }

    /// <summary>The planned time outlasts the limit, like the assignment. The work does not begin any more.</summary>
    [Fact]
    public async Task NobodyArrivesAtWorkThatANewLimitHides()
    {
        var call = await TakeCallAsync(Telephone);
        var visit = await PlanVisitAsync(call);

        await LimitToAsync(Member, OtherType);

        Assert.Equal(
            (HttpStatusCode.Forbidden, "work_type_grant.not_allowed"), (await TryArriveAsync(Technician, visit)).Refusal);
        var own = await Technician.ReadAsync($"visits/{visit.Id}");
        Assert.True(IsEmpty(own, "work"));
        AssertSilent(own, call);
    }

    /// <summary>Whoever is there can leave. Otherwise the visit would run until a planner ends it.</summary>
    [Fact]
    public async Task ARunningVisitEndsAlsoAfterANewLimit()
    {
        var call = await TakeCallAsync(Telephone);
        var visit = await ArriveAsync(await PlanVisitAsync(call));

        await LimitToAsync(Member, OtherType);

        var finished = await TryFinishAsync(Technician, visit);
        Assert.Equal(HttpStatusCode.OK, finished.Status);
        Assert.True(IsEmpty(finished.Body, "work"));
        AssertSilent(finished.Body, call);
    }

    private static JsonElement BookingIn(JsonElement capacity) => Assert.Single(
        ItemsOf(capacity).SelectMany(person => person.GetProperty("bookings").EnumerateArray()));

    private static void AssertSilent(JsonElement answer, Guid call)
    {
        var text = answer.GetRawText();
        Assert.DoesNotContain(Hidden, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Caller, text, StringComparison.Ordinal);
        Assert.DoesNotContain(call.ToString(), text, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<IEnumerable<Guid>> PoolAsync() => ItemsOf(
        await planner.Client.ReadAsync($"work-schedule/pool?facilityId={Organization.FacilityId}")).Select(WorkOf);

    private Task<JsonElement> CapacityAsync() => planner.Client.ReadAsync(
        $"work-schedule/capacity?facilityId={Organization.FacilityId}&from={Text(Today)}&days=1");

    private async Task<string> ExportAsync()
    {
        using var browser = await Api.SignInAsync(Organization, EmailOf(Limited));
        using var response = await browser.GetAsync(
            $"/api/v1/orgs/{Organization.Id}/service-calls/export?format=Csv&language=en");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(Token));
    }
}
