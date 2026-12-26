using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class InspectionProgramTests(DatabaseFixture database) : InspectionRoundTestBase(database)
{
    [Fact]
    public async Task AProgramKeepsItsCheckpointsInOrder()
    {
        var (first, second) = (await PublishedAsync(), await WeighedAsync());
        var roof = await AddPlaceAsync("ROOF", Organization.FacilityId);

        var created = await AddProgramAsync(Daily(Stop(second, roof, " Take the key. "), Stop(first)));

        var stops = created.Body.GetProperty("terms").GetProperty("checkpoints");
        Assert.Equal(
            [second, first], stops.EnumerateArray().Select(stop => stop.GetProperty("procedureId").GetGuid()));
        Assert.Equal("Take the key.", TextOf(stops[0], "hint"));
        var label = created.Body.GetProperty("labels")[0];
        Assert.Equal("ROOF", label.GetProperty("path").EnumerateArray().Last().GetString());
        Assert.Equal("Check the pump", TextOf(label, "procedureTitle"));
        Assert.Equal(At(Today.AddDays(1)), ItemOf(created.Body).GetProperty("nextAt").GetDateTimeOffset());
    }

    /// <summary>The first periods after today, with a day that is left out and the end of the program.</summary>
    [Fact]
    public async Task ThePeriodsAreThoseOfAMaintenanceSchedule()
    {
        var procedure = await PublishedAsync();
        var day = Today.AddDays(1);
        var terms = Changed(Daily(Stop(procedure)), ("skippedDays", new[] { day }), ("timeZone", "Asia/Tokyo"));

        var created = await AddProgramAsync(terms);

        // Tokyo has no summer time: 06:00 there is 21:00 UTC of the day before.
        Assert.Equal(At(day, 21 * Hour), ItemOf(created.Body).GetProperty("nextAt").GetDateTimeOffset());
        var ended = await Planner.PostAsync(
            Programs, new { facilityId = Organization.FacilityId, terms = Changed(terms, ("endsOn", day)) });
        Assert.Equal("maintenance.no_period", ErrorOf(ended, "endsOn"));
    }

    [Theory]
    [InlineData("windowMinutes", 1441, "windowMinutes", "inspection_program.window_range")]
    [InlineData("windowMinutes", 0, "windowMinutes", "inspection_program.window_range")]
    [InlineData("every", 0, "every", "recurrence.every_range")]
    [InlineData("timeZone", "Nowhere/Nowhere", "timeZone", "not_supported")]
    [InlineData("checkpoints", null, "checkpoints", "inspection_program.checkpoints_range")]
    [InlineData("name", " ", "name", "required")]
    public async Task AProgramRefusesWrongValues(string field, object? value, string named, string error)
    {
        var terms = Changed(Daily(Stop(await PublishedAsync())), (field, value));

        var refused = await Planner.PostAsync(Programs, new { facilityId = Organization.FacilityId, terms });

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(error, ErrorOf(refused, named));
    }

    [Fact]
    public async Task AProgramRefusesWhatItCannotUse()
    {
        var procedure = await PublishedAsync();
        var site = await Admin.AddFacilityAsync("OTHER");
        var elsewhere = await AddPlaceAsync("ELSE", site);
        var draft = (await Admin.PostAsync("procedures", new { code = "DRAFT", title = "Not published" })).Id;
        var requester = await SignInAsync("requester", Role.Requester);

        await RefusesAsync(Stop(procedure, elsewhere), "checkpoints[1].locationId");
        await RefusesAsync(Stop(draft), "checkpoints[1].procedureId");
        await RefusesAsync(
            new { locationId = Hall, procedureId = procedure, assigneeId = requester.Member }, "checkpoints[1].assigneeId");
        var nowhere = await Planner.PostAsync(Programs, new
        {
            facilityId = Organization.FacilityId,
            terms = Daily(new { procedureId = procedure, assigneeId = Technician.Member }),
        });
        Assert.Equal("required", ErrorOf(nowhere, "checkpoints[0].locationId"));

        async Task RefusesAsync(object checkpoint, string field)
        {
            var refused = await Planner.PostAsync(
                Programs, new { facilityId = Organization.FacilityId, terms = Daily(Stop(procedure), checkpoint) });
            Assert.Equal(WrongTarget, refused.Refusal);
            Assert.Equal([field], refused.Fields);
        }
    }

    [Fact]
    public async Task OnlyPlannersOfTheFacilityChangeAProgram()
    {
        var procedure = await PublishedAsync();
        var terms = Daily(Stop(procedure));
        var program = await AddProgramAsync(terms);
        var stranger = await SignInAsync("stranger", Role.Technician);

        // The responsible person reads it, to start a round by hand.
        Assert.False((await Walker.ReadAsync($"{Programs}/{program.Id}")).GetProperty("canChange").GetBoolean());
        Assert.Equal(Forbidden, (await Walker.PutAsync($"{Programs}/{program.Id}", new { version = 1, terms })).Refusal);
        Assert.Equal(Forbidden, (await Walker.PostAsync(
            Programs, new { facilityId = Organization.FacilityId, terms })).Refusal);
        Assert.Equal(NotFound, (await stranger.Client.GetAsync($"{Programs}/{program.Id}")).Refusal);
        Assert.Equal(NotFound, (await stranger.Client.PostAsync($"{Programs}/{program.Id}/rounds", new { })).Refusal);

        var changed = await Planner.PutAsync(
            $"{Programs}/{program.Id}", new { version = 1, terms = Changed(terms, ("isActive", false)) });
        Assert.Equal(JsonValueKind.Null, ItemOf(changed.Body).GetProperty("nextAt").ValueKind);
        Assert.Equal(
            Outdated, (await Planner.PutAsync($"{Programs}/{program.Id}", new { version = 1, terms })).Refusal);
    }

    /// <summary>The period was due before anybody changed the program, so it keeps the old checkpoint.</summary>
    [Fact]
    public async Task AChangeMakesTheRoundThatIsDueFirst()
    {
        var (old, next) = (await PublishedAsync(), await WeighedAsync());
        var program = await AddProgramAsync(Daily(Stop(old)));
        await GoToAsync(At(Today.AddDays(1)));

        var changed = await Planner.PutAsync(
            $"{Programs}/{program.Id}", new { version = 1, terms = Daily(Stop(next)) });

        Assert.Equal(HttpStatusCode.OK, changed.Status);
        var round = await RoundAsync(Assert.Single(await RoundsOfAsync(program.Id)));
        Assert.Equal(old, Assert.Single(StopsOf(round)).GetProperty("procedure").GetProperty("procedureId").GetGuid());
    }

    private static string? ErrorOf(Answer answer, string field) =>
        answer.Body.GetProperty("errors").GetProperty(field)[0].GetString();
}
