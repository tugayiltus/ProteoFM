using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using Xunit;

namespace ProteoFM.IntegrationTests;

/// <summary>The analysis of kinds of failure, and the effectiveness from entered amounts.</summary>
public sealed class FailureAnalysisTests(DatabaseFixture database) : DowntimeTestBase(database)
{
    private const string Analyses = "failure-analyses";

    [Fact]
    public async Task AnAnalysisKeepsItsHistoryAndOnlyShowsTheProductAsAProduct()
    {
        var mode = await AddFailureModeAsync("Bearing seized");
        var created = await Planner.PostAsync(Analyses, Of(mode, RatingOf(8, 5, 4), asset: Pump));
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        Assert.Equal(160, created.Body.GetProperty("productOfRatings").GetInt32());
        Assert.DoesNotContain("robabilit", created.Body.ToString(), StringComparison.Ordinal);

        var changed = await ChangeAsync(created, RatingOf(8, 2, 4));

        Assert.True(changed.Status == HttpStatusCode.OK, $"{changed.Status} {changed.Body}");
        Assert.Equal(64, changed.Body.GetProperty("productOfRatings").GetInt32());
        var before = Assert.Single(ItemsOf(await Technician.ReadAsync($"{Analyses}/{created.Id}/history")));
        Assert.Equal(160, before.GetProperty("productOfRatings").GetInt32());
        Assert.Equal("New grease.", before.GetProperty("reason").GetString());
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"), (await ChangeAsync(created, RatingOf(1, 1, 1))).Refusal);
    }

    [Fact]
    public async Task AnAnalysisOfACategoryCountsForItsAssets()
    {
        var mode = await AddFailureModeAsync("Seal leaks");
        var category = (Guid)(await Organization.ExecuteAsync(
            "SELECT category_id FROM org.assets WHERE id = $1", Pump))!;

        var created = await Planner.PostAsync(Analyses, Of(mode, RatingOf(3, 3, 3), category: category));

        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        Assert.Single(ItemsOf(await Planner.ReadAsync($"{Analyses}?assetId={Pump}")));
        Assert.Single(ItemsOf(await Planner.ReadAsync($"{Analyses}?categoryId={category}&isActive=true")));
    }

    [Fact]
    public async Task WrongValuesAndTargetsAreRefused()
    {
        var mode = await AddFailureModeAsync("Bearing seized");

        Assert.Equal(
            ["rating.detection", "rating.severity"],
            (await Planner.PostAsync(Analyses, Of(mode, RatingOf(11, 5, 0), asset: Pump))).Fields.Order());
        Assert.Equal(["assetId"], (await Planner.PostAsync(Analyses, Of(mode, RatingOf(1, 1, 1)))).Fields);
        Assert.Equal(
            ["failureModeId"],
            (await Planner.PostAsync(Analyses, Of(Guid.CreateVersion7(), RatingOf(1, 1, 1), asset: Pump))).Fields);
    }

    [Fact]
    public async Task APersonOfAnotherSiteSeesAndChangesNothing()
    {
        var mode = await AddFailureModeAsync("Bearing seized");
        var created = await Planner.PostAsync(Analyses, Of(mode, RatingOf(8, 5, 4), asset: Pump));
        var category = (Guid)(await Organization.ExecuteAsync(
            "SELECT category_id FROM org.assets WHERE id = $1", Pump))!;
        var site = (await Admin.PostAsync(
            "locations", new { kind = "Facility", code = "FAR", name = "Far", timeZone = "UTC" })).Id;
        var person = await SignInAsync("far-planner", Role.Requester);
        await Organization.GrantAsync(person.Member, site, Role.Planner);

        Assert.Empty(ItemsOf(await person.Client.ReadAsync(Analyses)));
        Assert.Equal(NoSuchRecord, (await person.Client.GetAsync($"{Analyses}/{created.Id}/history")).Refusal);
        Assert.Equal(NoSuchRecord, (await ChangeAsync(created, RatingOf(1, 1, 1), person.Client)).Refusal);
        Assert.Equal(
            ["assetId"], (await person.Client.PostAsync(Analyses, Of(mode, RatingOf(1, 1, 1), asset: Pump))).Fields);
        Assert.Equal(
            NotAllowed,
            (await person.Client.PostAsync(Analyses, Of(mode, RatingOf(1, 1, 1), category: category))).Refusal);
        Assert.Equal(
            NotAllowed, (await Technician.PostAsync(Analyses, Of(mode, RatingOf(1, 1, 1), asset: Pump))).Refusal);
    }

    [Fact]
    public async Task EffectivenessNamesWhatIsMissingAndGivesNoFigure()
    {
        var start = Now.AddHours(-10);
        var none = await FiguresAsync();
        Assert.Equal(4, none.GetProperty("missing").GetArrayLength());

        var first = await ProduceAsync(start, good: null);
        Assert.True(first.Status == HttpStatusCode.Created, $"{first.Status} {first.Body}");
        var partly = await FiguresAsync();
        Assert.Equal("GoodAmount", Assert.Single(partly.GetProperty("missing").EnumerateArray()).GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, partly.GetProperty("effectiveness").ValueKind);

        Assert.Equal(
            (HttpStatusCode.Conflict, "production.overlaps"), (await ProduceAsync(start.AddHours(1), 630)).Refusal);
        var withdrawn = await Planner.PostAsync(
            $"production-records/{first.Id}/withdraw", new { version = 1, reason = "The good amount was missing." });
        Assert.Equal(HttpStatusCode.OK, withdrawn.Status);
        Assert.Equal(HttpStatusCode.Created, (await ProduceAsync(start, 630)).Status);
        await RecordAsync(Stop(start.AddHours(1), start.AddHours(1).AddMinutes(48)));
        await RecordAsync(Stop(start.AddHours(2), start.AddHours(3), isPlanned: true));

        var figures = await FiguresAsync();
        Assert.Empty(figures.GetProperty("missing").EnumerateArray());
        Assert.Equal(0.7875m, figures.GetProperty("effectiveness").GetDecimal());
        Assert.Equal(2, ItemsOf(await Technician.ReadAsync($"assets/{Pump}/production-records")).Count);
    }

    [Fact]
    public async Task ProductionIsCheckedAndNeedsTheRight()
    {
        Assert.Equal(["good"], (await ProduceAsync(Now.AddHours(-10), 701)).Fields);
        Assert.Equal(["endedAt"], (await ProduceAsync(Now, 1)).Fields);
        Assert.Equal(NotAllowed, (await ProduceAsync(Now.AddHours(-10), 1, Technician)).Refusal);
        Assert.Equal(NotAllowed, (await Technician.GetAsync($"assets/{Pump}/effectiveness")).Refusal);
    }

    private static object Of(Guid mode, object rating, Guid? asset = null, Guid? category = null) =>
        new { assetId = asset, categoryId = category, failureModeId = mode, rating };

    private static object RatingOf(int severity, int occurrence, int detection) => new
    {
        effect = "The pump stops.",
        cause = "Too little grease.",
        control = "Grease every week.",
        severity,
        occurrence,
        detection,
    };

    private Task<Answer> ChangeAsync(Answer analysis, object rating, OrganizationClient? person = null) =>
        (person ?? Planner).PutAsync(
            $"{Analyses}/{analysis.Id}",
            new { version = analysis.Version, rating, isActive = true, reason = "New grease." });

    private Task<Answer> ProduceAsync(DateTimeOffset start, decimal? good, OrganizationClient? person = null) =>
        (person ?? Planner).PostAsync($"assets/{Pump}/production-records", new
        {
            startedAt = start,
            endedAt = start.AddHours(8),
            plannedMinutes = 480,
            produced = 700,
            good,
            idealPerHour = 100,
            unit = "piece",
        });

    private async Task<System.Text.Json.JsonElement> FiguresAsync() =>
        (await Planner.ReadAsync($"assets/{Pump}/effectiveness")).GetProperty("figures");
}
