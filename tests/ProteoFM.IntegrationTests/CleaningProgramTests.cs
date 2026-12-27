using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What a program of cleaning says, and what it refuses.</summary>
public sealed class CleaningProgramTests(DatabaseFixture database, StorageFixture storage)
    : CleaningTestBase(database, storage), IClassFixture<StorageFixture>
{
    private static readonly string[] StrongProducts = ["Acid cleaner"];
    private static readonly string[] ListWithAnEmptyLine = ["Mop", " "];

    [Fact]
    public async Task AProgramHasAZonePlacesInTheirOrderAShiftAFrequencyPeopleAndLists()
    {
        var created = await AddCleaningAsync("Night", Places[2], Places[0]);

        var read = await Planner.ReadAsync($"{CleaningPrograms}/{created.Id}");
        var cleaning = read.GetProperty("cleaning");
        var terms = read.GetProperty("program").GetProperty("terms");

        Assert.Equal(Zone, cleaning.GetProperty("zoneId").GetGuid());
        Assert.Equal("ZONE", TextOf(read, "zoneName"));
        Assert.Equal("Night", TextOf(cleaning, "shift"));
        Assert.Equal(["Neutral cleaner"], cleaning.GetProperty("products").EnumerateArray().Select(row => row.GetString()));
        Assert.Equal(["Mop", "Bucket"], cleaning.GetProperty("equipment").EnumerateArray().Select(row => row.GetString()));
        Assert.Equal(("Day", 1), (TextOf(terms, "unit"), terms.GetProperty("every").GetInt32()));
        var stops = terms.GetProperty("checkpoints").EnumerateArray().ToList();
        Assert.Equal([Places[2], Places[0]], stops.Select(row => row.GetProperty("locationId").GetGuid()));
        Assert.All(stops, row => Assert.Equal(Technician.Member, row.GetProperty("assigneeId").GetGuid()));
    }

    [Fact]
    public async Task ARoundKeepsWhatTheProgramSaidWhenItWasMade()
    {
        var program = await AddCleaningAsync("Early", Places[0], Places[1]);
        var before = await StartCleaningAsync(program.Id);

        var changed = await Planner.PutAsync($"{CleaningPrograms}/{program.Id}", new
        {
            version = program.Body.GetProperty("program").GetProperty("version").GetInt32(),
            terms = Daily(Stops(Places[1])),
            cleaning = Changed(Terms("Late"), ("products", StrongProducts)),
        });
        Assert.True(changed.Status == HttpStatusCode.OK, $"change: {changed.Status} {changed.Body}");
        var after = await StartCleaningAsync(program.Id);

        var first = ItemOf(await CleaningAsync(before));
        Assert.Equal(("Early", 2), (TextOf(first, "shift"), first.GetProperty("round").GetProperty("checkpoints").GetInt32()));
        Assert.Equal("Neutral cleaner", first.GetProperty("products")[0].GetString());
        var second = ItemOf(after);
        Assert.Equal(("Late", 1), (TextOf(second, "shift"), second.GetProperty("round").GetProperty("checkpoints").GetInt32()));
        Assert.Equal("Acid cleaner", second.GetProperty("products")[0].GetString());
    }

    [Fact]
    public async Task ARoundIsMadeByItselfAtItsTime()
    {
        var program = await AddCleaningAsync();
        await GoToAsync(At(Today.AddDays(1)));

        await SweepAsync();

        var made = Assert.Single(ItemsOf(await Planner.ReadAsync($"{CleaningRounds}?programId={program.Id}&zoneId={Zone}")));
        Assert.Equal(("Waiting", "ZONE", "Early"), (TextOf(made, "state"), TextOf(made, "zoneName"), TextOf(made, "shift")));
        Assert.Equal(3, made.GetProperty("round").GetProperty("checkpoints").GetInt32());
    }

    [Fact]
    public async Task APlaceIsInsideTheZoneAndStandsThereOnce()
    {
        var outside = await TryAddCleaningAsync(Daily(Stops(Places[0], Hall)), Terms());
        var twice = await TryAddCleaningAsync(Daily(Stops(Places[0], Places[0])), Terms());
        var none = await TryAddCleaningAsync(
            Daily(new { assetId = Guid.NewGuid(), procedureId = Procedure, assigneeId = Technician.Member }), Terms());

        Assert.Equal((HttpStatusCode.BadRequest, "cleaning.outside_zone"), (outside.Status, FaultOf(outside, "checkpoints[1].locationId")));
        Assert.Equal((HttpStatusCode.BadRequest, "cleaning.place_twice"), (twice.Status, FaultOf(twice, "checkpoints[1].locationId")));
        Assert.Equal((HttpStatusCode.BadRequest, "cleaning.place_only"), (none.Status, FaultOf(none, "checkpoints[0].locationId")));
        Assert.Empty(ItemsOf(await Planner.ReadAsync(CleaningPrograms)));
    }

    [Fact]
    public async Task TheZoneItselfCanBeAPlace() =>
        Assert.Equal(HttpStatusCode.Created, (await TryAddCleaningAsync(Daily(Stops(Zone)), Terms())).Status);

    /// <summary>Without both photos nobody could tell later what the place looked like before and after.</summary>
    [Fact]
    public async Task TheProcedureAsksForAPhotoBeforeAndOneAfter()
    {
        var question = new { type = "yesNo", id = Seal, phase = "Work", label = "Is it clean?", isRequired = true };
        var none = await PublishedWithAsync(question);
        var onlyAfter = await PublishedWithAsync(question, PhotoField(After, "HandOver"));
        var optional = await PublishedWithAsync(
            question, PhotoField(Before, "Start", isRequired: false), PhotoField(After, "HandOver"));

        var refused = await TryAddCleaningAsync(
            Daily(Stop(none, Places[0]), Stop(onlyAfter, Places[1]), Stop(optional, Places[2])), Terms());

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.All([0, 1, 2], index =>
            Assert.Equal("cleaning.no_photos", FaultOf(refused, $"checkpoints[{index}].procedureId")));
    }

    [Fact]
    public async Task TheShiftAndTheListsHaveLimits()
    {
        var refused = await TryAddCleaningAsync(Daily(Stops()), Changed(
            Terms(), ("shift", " "), ("products", Enumerable.Repeat("Soap", 51)), ("equipment", ListWithAnEmptyLine)));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["equipment", "products", "shift"], refused.Fields.Order(StringComparer.Ordinal));
        Assert.Equal("cleaning.items_range", FaultOf(refused, "products"));
    }

    [Fact]
    public async Task AnUnknownZoneIsRefused() => Assert.Equal(
        ["zoneId"], (await TryAddCleaningAsync(Daily(Stops()), Changed(Terms(), ("zoneId", Guid.NewGuid())))).Fields);

    [Fact]
    public async Task ProgramsOfInspectionsAndOfCleaningDoNotMix()
    {
        var inspecting = await AddProgramAsync(Daily(Stop(Procedure)));
        var cleaning = await AddCleaningAsync();
        var change = new { version = 1, terms = Daily(Stops()), cleaning = Terms() };

        Assert.Equal(inspecting.Id, IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync(Programs)))));
        Assert.Equal(cleaning.Id, IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync(CleaningPrograms)))));
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.GetAsync($"{CleaningPrograms}/{inspecting.Id}")).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.PutAsync($"{CleaningPrograms}/{inspecting.Id}", change)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await Planner.PutAsync($"{Programs}/{cleaning.Id}", change)).Status);
        Assert.Equal(
            HttpStatusCode.NotFound, (await Planner.PostAsync($"{CleaningPrograms}/{inspecting.Id}/rounds", new { })).Status);
        Assert.Empty(await RoundsOfAsync(inspecting.Id));
    }

    [Fact]
    public async Task OnlyAPlannerWritesAProgram()
    {
        var program = await AddCleaningAsync();
        var requester = await SignInAsync("requester", Role.Requester);
        var body = new { facilityId = Organization.FacilityId, terms = Daily(Stops()), cleaning = Terms() };

        Assert.Equal(Forbidden, (await Walker.PostAsync(CleaningPrograms, body)).Refusal);
        Assert.Equal(Forbidden, (await requester.Client.PostAsync(CleaningPrograms, body)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Walker.GetAsync($"{CleaningPrograms}/{program.Id}")).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await requester.Client.GetAsync($"{CleaningPrograms}/{program.Id}")).Status);
    }
}
