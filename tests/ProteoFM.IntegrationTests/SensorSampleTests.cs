using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>What a connection sends is kept once, and every sample gets its own answer (I2).</summary>
public sealed class SensorSampleTests(DatabaseFixture database) : ChannelTestBase(database)
{
    private const string Main = "main";

    private static readonly string[] Sending = ["SendSamples"];
    private static readonly (HttpStatusCode, string) WrongKey = (HttpStatusCode.Unauthorized, "integration.key_invalid");
    private static readonly (HttpStatusCode, string) MissingScope =
        (HttpStatusCode.Forbidden, "integration.scope_missing");

    [Fact]
    public async Task TheSameSampleCountsOnceAfterTheConnectionCameBack()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();
        var first = SampleOf(Main, Now.AddMinutes(-30), 100);
        var second = SampleOf(Main, Now.AddMinutes(-15), 101);
        var third = SampleOf(Main, Now, 102);

        Assert.Equal(["Stored", "Stored"], OutcomesOf(await PushAsync(key, [first, second])));

        // The gateway did not see the answer, so it sends the last batch again together with the new value.
        var again = await PushAsync(key, [first, second, third, third]);

        Assert.Equal(["Repeated", "Repeated", "Stored", "Repeated"], OutcomesOf(again));
        Assert.Equal(
            (1, 3, 0, 0),
            (again.Body.GetProperty("stored").GetInt32(), again.Body.GetProperty("repeated").GetInt32(),
                again.Body.GetProperty("conflicts").GetInt32(), again.Body.GetProperty("refused").GetInt32()));
        Assert.Equal(3, await CountSamplesAsync());
    }

    [Fact]
    public async Task AnotherValueForTheSameTimeIsToldAndChangesNothing()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();
        var time = Now.AddMinutes(-15);
        await StoreAsync(key, SampleOf(Main, time, 100));

        var answer = await PushAsync(
            key, [SampleOf(Main, time, 200), SampleOf(Main, time, 100, quality: "Bad"), SampleOf(Main, time, 100)]);

        Assert.Equal(["Conflict", "Conflict", "Repeated"], OutcomesOf(answer));
        Assert.Equal(100m, await Organization.ExecuteAsync(
            "SELECT value FROM org.samples WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task EveryWrongSampleGetsItsReasonAndTheGoodOnesAreKept()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();

        var answer = await PushAsync(key,
        [
            SampleOf("other", Now, 1),
            SampleOf(Main, Now, 1, unit: "MWh"),
            SampleOf(Main, Now, -1),
            SampleOf(Main, Now, 1_000_000_000_000_000),
            SampleOf(Main, Now.AddSeconds(1), 1),
            SampleOf(Main, Now.AddDays(-31), 1),
            SampleOf(Main, Now, 1),
        ]);

        Assert.Equal(
            ["UnknownChannel", "WrongUnit", "OutOfRange", "OutOfRange", "Future", "TooOld", "Stored"], OutcomesOf(answer));
        Assert.Equal(1, await CountSamplesAsync());
    }

    [Fact]
    public async Task ABatchIsBounded()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();

        Assert.Equal(["samples"], (await PushAsync(key, [])).Fields);
        Assert.Equal(
            ["samples"],
            (await PushAsync(key, [.. Enumerable.Range(0, 501).Select(row => SampleOf(Main, Now.AddSeconds(-row), 1))]))
                .Fields);
        Assert.Equal(0, await CountSamplesAsync());
    }

    [Fact]
    public async Task OnlyAKeyWithThisScopeSendsSamples()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var reader = await ConnectAsync("reader", "ReadDatasets");
        SampleBody[] batch = [SampleOf(Main, Now, 1)];

        foreach (var path in new[] { Samples, $"{Samples}/check" })
        {
            Assert.Equal(WrongKey, (await PushAsync(key: null, batch, path)).Refusal);
            Assert.Equal(WrongKey, (await PushAsync("not-a-key", batch, path)).Refusal);
            Assert.Equal(MissingScope, (await PushAsync(reader, batch, path)).Refusal);
        }

        Assert.Equal(0, await CountSamplesAsync());
    }

    [Fact]
    public async Task AConnectionReachesOnlyChannelsOfItsSystemAndItsSites()
    {
        var far = await Admin.AddFacilityAsync("B2");
        await AddChannelAsync(ChannelOf(await AddFarMeterAsync(far), "far"));
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var near = await ConnectAsync();
        var other = await ConnectAsync("other-gateway");
        SampleBody[] batch = [SampleOf("far", Now, 1), SampleOf(Main, Now, 1)];

        Assert.Equal(["UnknownChannel", "UnknownChannel"], OutcomesOf(await PushAsync(other, batch)));
        Assert.Equal(["UnknownChannel", "Stored"], OutcomesOf(await PushAsync(near, batch)));

        await RevokeAsync();
        var both = await ConnectAsync(sites: [Organization.FacilityId, far]);
        Assert.Equal(["Stored", "Repeated"], OutcomesOf(await PushAsync(both, batch)));
    }

    [Fact]
    public async Task AChannelOutOfUseTakesNoSample()
    {
        var channel = await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();
        Assert.Equal(HttpStatusCode.OK, (await UseChannelAsync(channel, isActive: false)).Status);

        Assert.Equal(["UnknownChannel"], OutcomesOf(await PushAsync(key, [SampleOf(Main, Now, 1)])));
    }

    [Fact]
    public async Task TheSameKeyOfAChannelInTwoOrganizationsNeverMixes()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var ours = await ConnectAsync();
        var other = await TestOrganization.CreateAsync(Database);
        var stranger = new OrganizationClient(await Api.SignInAsync(other), other);
        var issued = await stranger.PostAsync("integrations/connectors", new
        {
            name = "Theirs",
            sourceSystem = Building,
            scopes = Sending,
            facilityIds = new[] { other.FacilityId },
            validDays = 365,
        });
        Assert.Equal(HttpStatusCode.Created, issued.Status);
        var theirs = TextOf(issued.Body, "key")!;

        Assert.Equal(["UnknownChannel"], OutcomesOf(await PushAsync(theirs, [SampleOf(Main, Now, 9)])));
        Assert.Equal(["Stored"], OutcomesOf(await PushAsync(ours, [SampleOf(Main, Now, 1)])));
        Assert.Equal(1, await CountSamplesAsync());
    }

    [Fact]
    public async Task BatchesAtTheSameMomentKeepEachSampleOnce()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main));
        var key = await ConnectAsync();
        SampleBody[] batch = [SampleOf(Main, Now.AddMinutes(-15), 1), SampleOf(Main, Now, 2)];

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PushAsync(key, batch)));

        Assert.Equal(2, answers.SelectMany(OutcomesOf).Count(outcome => outcome == "Stored"));
        Assert.Equal(8, answers.SelectMany(OutcomesOf).Count(outcome => outcome == "Repeated"));
        Assert.Equal(2, await CountSamplesAsync());
    }

    [Fact]
    public async Task TheCheckAnswersLikeTheDeliveryAndKeepsNothing()
    {
        await AddChannelAsync(ChannelOf(await AddEnergyMeterAsync(), Main, unit: "Wh"));
        var key = await ConnectAsync();
        SampleBody[] batch =
        [
            SampleOf(Main, Now, 1500, unit: "Wh"), SampleOf(Main, Now, 1500, unit: "Wh"), SampleOf(Main, Now, 1),
        ];

        var check = await PushAsync(key, batch, $"{Samples}/check");

        Assert.Equal(["Stored", "Repeated", "WrongUnit"], OutcomesOf(check));
        var first = check.Body.GetProperty("items")[0];
        Assert.Equal((1.5m, KilowattHour), (first.GetProperty("meterValue").GetDecimal(), TextOf(first, "meterUnit")));
        Assert.Equal(0, await CountSamplesAsync());
        Assert.Equal(check.Body.ToString(), (await PushAsync(key, batch)).Body.ToString());
    }
}
