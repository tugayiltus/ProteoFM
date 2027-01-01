using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The manuals of the manufacturers with their editions (A30, ADR-0086).</summary>
[Collection(nameof(RunsAlone))]
public sealed class ManualTests(DatabaseFixture database, StorageFixture storage, MailFixture mail)
    : ManualTestBase(database, storage, mail), IClassFixture<StorageFixture>, IClassFixture<MailFixture>
{
    [Fact]
    public async Task AManualOfAnotherModelOfTheSameMakerNeverFits()
    {
        var asset = await AddMachineAsync();
        await AddReadyManualAsync(("model", "PX-201"));
        await AddReadyManualAsync(("model", "PX-20"));
        await AddReadyManualAsync(("model", "px-200"));
        await AddReadyManualAsync(("manufacturer", "Pumpworks GmbH"));

        var none = await Admin.ReadAsync($"assets/{asset}/manuals");
        Assert.Equal("manual.none_fits", TextOf(none, "reason"));
        Assert.Empty(none.GetProperty("manuals").EnumerateArray());

        var right = await AddReadyManualAsync();
        var one = await Admin.ReadAsync($"assets/{asset}/manuals");
        Assert.Null(TextOf(one, "reason"));
        Assert.Equal([right], IdsOf(one.GetProperty("manuals")));
    }

    [Theory]
    [InlineData(null, Model)]
    [InlineData(Maker, null)]
    public async Task AnAssetWithoutMakerOrModelIsToldWhy(string? maker, string? model)
    {
        await AddReadyManualAsync();

        var answer = await Admin.ReadAsync($"assets/{await AddMachineAsync(maker, model)}/manuals");

        Assert.Equal("manual.asset_without_model", TextOf(answer, "reason"));
        Assert.Empty(answer.GetProperty("manuals").EnumerateArray());
    }

    [Fact]
    public async Task ANewEditionEndsTheOneBefore()
    {
        var asset = await AddMachineAsync();
        var first = await AddReadyManualAsync();

        var second = await ReplaceAsync(first, "2.0", startsIn: -2);

        var old = await Admin.ReadAsync($"{Manuals}/{first}");
        Assert.False(old.GetProperty("isInForce").GetBoolean());
        Assert.Equal(second, old.GetProperty("replacedById").GetGuid());
        Assert.Equal(Day(-2).ToString("O", null), TextOf(old, "endsOn"));
        var current = await Admin.ReadAsync($"{Manuals}/{second}");
        Assert.Equal(first, current.GetProperty("seriesId").GetGuid());
        Assert.Equal(Model, TextOf(current, "model"));

        // The new one has no file yet, so nothing can come from it. The old one does not step in.
        var fitting = await Admin.ReadAsync($"assets/{asset}/manuals");
        Assert.Equal("manual.file_not_ready", TextOf(fitting, "reason"));
        Assert.Equal([second], IdsOf(fitting.GetProperty("manuals")));
        Assert.Equal((HttpStatusCode.Conflict, "manual.replaced"), (await TryReplaceAsync(first, "3.0")).Refusal);
    }

    [Fact]
    public async Task AnEditionThatStartsLaterLeavesTheOldOneInForceUntilThen()
    {
        var first = await AddReadyManualAsync();

        var second = await ReplaceAsync(first, "2.0", startsIn: 10);

        Assert.True((await Admin.ReadAsync($"{Manuals}/{first}")).GetProperty("isInForce").GetBoolean());
        Assert.False((await Admin.ReadAsync($"{Manuals}/{second}")).GetProperty("isInForce").GetBoolean());
        var inForce = await Admin.ReadAsync($"{Manuals}?isInForce=true&seriesId={first}");
        Assert.Equal([first], IdsOf(inForce.GetProperty("items")));
    }

    [Theory]
    [InlineData(5, null)]
    [InlineData(-30, -5)]
    public async Task AManualOutsideItsTimeIsNotInForce(int startsIn, int? endsIn)
    {
        var asset = await AddMachineAsync();
        await AddReadyManualAsync(("startsOn", Day(startsIn)), ("endsOn", endsIn is { } end ? Day(end) : null));

        Assert.Equal("manual.not_in_force", TextOf(await Admin.ReadAsync($"assets/{asset}/manuals"), "reason"));
    }

    [Fact]
    public async Task AWithdrawnManualStaysReadableAndGoesOutOfForce()
    {
        var manual = await AddReadyManualAsync();

        await WithdrawAsync(manual);

        var read = await Admin.ReadAsync($"{Manuals}/{manual}");
        Assert.False(read.GetProperty("isInForce").GetBoolean());
        Assert.Equal("The maker recalled it.", TextOf(read, "withdrawalReason"));
        Assert.Equal(TestImages.Pdf, await Admin.ReadBytesAsync($"files/{read.GetProperty("file").GetProperty("id")}/content"));
        Assert.Equal(Withdrawn, (await TryWithdrawAsync(manual)).Refusal);

        // The same edition can be entered again, for example with the right file.
        await ReplaceAsync(manual, "1.0");
    }

    [Fact]
    public async Task AManualTakesOnePdfAndNothingElse()
    {
        var manual = await AddManualAsync();

        Assert.Equal(
            (HttpStatusCode.BadRequest, "file.type"),
            (await UploadManualAsync(Admin, manual, "image/jpeg", TestImages.Photo())).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await UploadManualAsync(Admin, manual)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "manual.has_file"), (await UploadManualAsync(Admin, manual)).Refusal);
        var withdrawn = await AddManualAsync(("edition", "0.9"));
        await WithdrawAsync(withdrawn);
        Assert.Equal(Withdrawn, (await UploadManualAsync(Admin, withdrawn)).Refusal);
    }

    [Fact]
    public async Task ThePagesAndTheDatesHaveToMakeSense()
    {
        var refused = await Admin.PostAsync(
            Manuals, Manual(("title", " "), ("endsOn", Day(-30)), ("pageCount", 0)));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["endsOn", "pageCount", "title"], refused.Fields.Order(StringComparer.Ordinal));
        var manual = await AddManualAsync();
        Assert.Equal(["startsOn"], (await TryReplaceAsync(manual, "0.5", startsIn: -31)).Fields);
        Assert.Equal((HttpStatusCode.Conflict, "manual.edition_taken"), (await TryReplaceAsync(manual, "1.0")).Refusal);
        Assert.Equal(OldVersion, (await TryReplaceAsync(manual, "2.0", version: 7)).Refusal);
        Assert.Equal(OldVersion, (await TryWithdrawAsync(manual, version: 7)).Refusal);
    }

    [Fact]
    public async Task OfTwoNewEditionsAtOnceOneWins()
    {
        var manual = await AddManualAsync();

        var answers = await Task.WhenAll(
            TryReplaceAsync(manual, "2.0", version: 1), TryReplaceAsync(manual, "2.1", version: 1));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        Assert.Single(answers, answer => answer.Status != HttpStatusCode.Created && answer.Refusal == OldVersion);
    }

    /// <summary>With the assistance off, manuals are kept, opened and used by hand.</summary>
    [Fact]
    public async Task WhoSeesAssetsReadsTheManualsAndOnlyTheKeeperChangesThem()
    {
        var manual = await AddReadyManualAsync();
        var file = (await Admin.ReadAsync($"{Manuals}/{manual}")).GetProperty("file").GetProperty("id").GetGuid();
        foreach (var role in new[] { Role.Technician, Role.Planner })
        {
            var person = (await SignInAsync($"reader-{role}".ToLowerInvariant(), role)).Client;
            Assert.Equal([manual], IdsOf((await person.ReadAsync(Manuals)).GetProperty("items")));
            Assert.Equal(TestImages.Pdf, await person.ReadBytesAsync($"files/{file}/content"));
            Assert.Equal(Forbidden, (await person.PostAsync(Manuals, Manual(("edition", "2")))).Refusal);
            Assert.Equal(Forbidden, (await TryReplaceAsync(manual, "2", person: person)).Refusal);
            Assert.Equal(Forbidden, (await TryWithdrawAsync(manual, person)).Refusal);
            Assert.Equal(Forbidden, (await UploadManualAsync(person, manual)).Refusal);
        }

        var requester = (await SignInAsync("requester", Role.Requester)).Client;
        Assert.Equal(Forbidden, (await requester.GetAsync(Manuals)).Refusal);
        Assert.Equal(Forbidden, (await requester.GetAsync($"{Manuals}/{manual}")).Refusal);
        Assert.Equal(NotFound, (await requester.GetAsync($"files/{file}/content")).Refusal);
    }

    [Fact]
    public async Task AnotherOrganizationFindsNoManual()
    {
        var manual = await AddReadyManualAsync();
        var asset = await AddMachineAsync();
        var stranger = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(stranger);
        var foreign = new OrganizationClient(browser, stranger);

        Assert.Empty(ItemsOf(await foreign.ReadAsync(Manuals)));
        Assert.Equal(NotFound, (await foreign.GetAsync($"{Manuals}/{manual}")).Refusal);
        Assert.Equal(NotFound, (await foreign.GetAsync($"assets/{asset}/manuals")).Refusal);
        Assert.Equal(NotFound, (await TryReplaceAsync(manual, "2", person: foreign)).Refusal);
        Assert.Equal(NotFound, (await TryWithdrawAsync(manual, foreign)).Refusal);
        Assert.Equal(NotFound, (await UploadManualAsync(foreign, manual)).Refusal);
    }

    [Fact]
    public async Task APersonOfAnotherSiteDoesNotReachTheManualsOfAnAssetHere()
    {
        var asset = await AddMachineAsync();
        var other = await SignInAsync("other", Role.Planner);
        await MoveToOtherSiteAsync(other);

        Assert.Equal(NotFound, (await other.Client.GetAsync($"assets/{asset}/manuals")).Refusal);
    }
}
