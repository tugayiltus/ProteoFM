using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Who names the codes of a system and says which asset a machine is (WB7, ADR-0083).</summary>
public sealed class MachineSettingsTests(DatabaseFixture database) : MachineTestBase(database)
{
    private static readonly (HttpStatusCode, string) OldVersion = (HttpStatusCode.Conflict, "version.conflict");

    [Fact]
    public async Task APlannerNamesACodeThatAMachineSentBefore()
    {
        await AddDeviceAsync();
        var key = await ConnectMachinesAsync();
        await ReviewsAsync(key, Opened("m1", Now.AddMinutes(-20)));
        var unknown = Assert.Single(ItemsOf(await Planner.ReadAsync("machine-codes?isNamed=false")));
        var path = $"machine-codes/{unknown.GetProperty("id").GetGuid()}";
        var body = new { version = unknown.GetProperty("version").GetInt32(), terms = StopTerms() };

        var named = await Planner.PutAsync(path, body);

        Assert.True(named.Status == HttpStatusCode.OK, $"{named.Status} {named.Body}");
        Assert.Equal((Meaning, StopCode), (TextOf(named.Body, "meaning"), TextOf(named.Body, "code")));
        Assert.True(named.Body.GetProperty("isDowntime").GetBoolean());
        Assert.False(IsEmpty(named.Body, "changedByName"));
        Assert.Equal(OldVersion, (await Planner.PutAsync(path, body)).Refusal);

        // The mark counts from the next start on. The alarm that was open before stays what it was.
        await ReviewsAsync(key, Opened("m2", Now.AddMinutes(-15)));
        Assert.Equal(0, await CountDowntimesAsync());
        await ReviewsAsync(key, Ended("m3", Now.AddMinutes(-10)), Opened("m4", Now.AddMinutes(-5)));
        Assert.Equal((1, 1), (await CountDowntimesAsync(), await CountWorkAsync()));
    }

    [Fact]
    public async Task ACodeIsInTheTableOnceForEachSystem()
    {
        await AddCodeAsync();
        var taken = await Planner.PostAsync(
            "machine-codes", new { sourceSystem = Controller, code = StopCode, terms = PlainTerms("Again") });
        var other = await Planner.PostAsync(
            "machine-codes", new { sourceSystem = "other", code = StopCode, terms = PlainTerms("Another machine") });

        Assert.Equal((HttpStatusCode.Conflict, "machine_code.exists"), taken.Refusal);
        Assert.Equal(HttpStatusCode.Created, other.Status);
        Assert.Single(ItemsOf(await Planner.ReadAsync("machine-codes?sourceSystem=other")));
    }

    [Fact]
    public async Task AMarkedCodeNeedsItsWorkAndAnotherOneTakesNone()
    {
        object[] incomplete =
        [
            new { meaning = Meaning, isDowntime = true },
            new { meaning = Meaning, isDowntime = false, workTypeId = WorkType, priority = "High" },
        ];

        foreach (var terms in incomplete)
        {
            var refused = await Planner.PostAsync("machine-codes", new { sourceSystem = Controller, code = "X", terms });
            Assert.NotEmpty(refused.Fields);
        }

        Assert.Empty(ItemsOf(await Planner.ReadAsync("machine-codes")));
    }

    [Fact]
    public async Task ACodeNeverCarriesASensitiveCategory()
    {
        await MakeSensitiveAsync(Category, Team);

        var refused = await Planner.PostAsync(
            "machine-codes", new { sourceSystem = Controller, code = StopCode, terms = StopTerms() });

        Assert.Equal(["categoryId"], refused.Fields);
    }

    [Fact]
    public async Task OnlyAPlannerOfTheWholeOrganizationNamesCodes()
    {
        await AddCodeAsync();
        var person = await SignInAsync("local", Role.Requester);
        await GiveOwnRoleAsync(person, "Site planner", "ManageWorkOrders", "ViewAssets", "ViewWorkOrders");
        var body = new { sourceSystem = Controller, code = "E300", terms = PlainTerms("Low oil") };

        Assert.Equal(NotAllowed, (await person.Client.PostAsync("machine-codes", body)).Refusal);
        Assert.Single(ItemsOf(await person.Client.ReadAsync("machine-codes")));
        Assert.Equal(NotAllowed, (await Technician.PostAsync("machine-codes", body)).Refusal);
        Assert.Equal(NotAllowed, (await Technician.GetAsync("machine-codes")).Refusal);
    }

    [Fact]
    public async Task AKeyNamesOneMachineInUse()
    {
        var first = await AddDeviceAsync();
        var second = await AddAssetAsync("P-2");
        var body = new { sourceSystem = Controller, key = Machine, assetId = second };

        Assert.Equal(
            (HttpStatusCode.Conflict, "machine_device.exists"), (await Planner.PostAsync("machine-devices", body)).Refusal);
        var stopped = await Planner.PutAsync($"machine-devices/{first}", new { version = 1, isActive = false });
        Assert.Equal(HttpStatusCode.OK, stopped.Status);
        Assert.Equal(
            ["UnknownDevice"], OutcomesOf(await SendAsync(await ConnectMachinesAsync(), Opened("m1", Now))));

        Assert.Equal(HttpStatusCode.Created, (await Planner.PostAsync("machine-devices", body)).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "machine_device.exists"),
            (await Planner.PutAsync($"machine-devices/{first}", new { version = 2, isActive = true })).Refusal);
        Assert.Equal(OldVersion, (await Planner.PutAsync($"machine-devices/{first}", new { version = 1, isActive = true })).Refusal);
    }

    [Fact]
    public async Task AMachineAtASiteThatAPersonDoesNotHaveStaysHidden()
    {
        var far = await Admin.AddFacilityAsync("B2");
        var asset = await AddAssetAsync("P-B2", far);
        await AddCodeAsync();
        var device = await AddDeviceAsync(asset, "far");
        await ReviewsAsync(await ConnectMachinesAsync(far), Ended("m1", Now, device: "far"), Opened("m2", Now.AddSeconds(-1), "W1", "far"));
        var person = await SignInAsync("local", Role.Requester);
        await GiveOwnRoleAsync(person, "Site planner", "ManageWorkOrders", "ViewAssets", "ViewWorkOrders");
        var message = (await EventsAsync("&needsReview=true"))[0].GetProperty("id").GetGuid();

        Assert.Empty(ItemsOf(await person.Client.ReadAsync("machine-devices")));
        Assert.Empty(ItemsOf(await person.Client.ReadAsync("machine-events")));
        Assert.Equal(NotFound, (await person.Client.GetAsync($"assets/{asset}/signals")).Refusal);
        Assert.Equal(NotFound, (await person.Client.PutAsync(
            $"machine-devices/{device}", new { version = 1, isActive = false })).Refusal);
        Assert.Equal(NotFound, (await person.Client.PostAsync(
            $"machine-events/{message}/review", new { version = 1, note = "x" })).Refusal);
        Assert.Equal(["assetId"], (await person.Client.PostAsync(
            "machine-devices", new { sourceSystem = Controller, key = "mine", assetId = asset })).Fields);
    }
}
