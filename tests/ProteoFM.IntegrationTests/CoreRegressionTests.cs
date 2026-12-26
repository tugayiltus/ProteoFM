using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Holds the behavior of the joined core before new contracts are built on it. Only what no other test shows stands here;
/// <c>docs/reference/test-ledger.md</c> names the test for each point.
/// </summary>
public sealed class CoreRegressionTests(DatabaseFixture database) : IAsyncLifetime
{
    private static readonly (HttpStatusCode, string) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private readonly string person = $"both-{Guid.NewGuid():N}@example.test";
    private ApiHost api = null!;
    private CoreScenario core = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        core = await CoreScenario.CreateAsync(database, api, person);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task TwoOrganizationsWithTheSameNamesAndOnePersonInBothNeverMix()
    {
        var other = await CoreScenario.CreateAsync(database, api, person);

        await AssertSeesOnlyAsync(core, other);
        await AssertSeesOnlyAsync(other, core);
    }

    [Fact]
    public async Task WorkOnAnAssetThatIsDownKeepsItsRecordThroughReturnClosingAndReopening()
    {
        var id = core.Request;
        await StepAsync(core.Admin, id, "approve", new
        {
            version = 1,
            workTypeId = core.WorkType,
            priority = "High",
            assignment = new { teamId = core.SecondTeam },
        });
        await StepAsync(core.Both, id, "claim");
        await StepAsync(core.Both, id, "start");
        api.Clock.Advance(TimeSpan.FromMinutes(25));
        await StepAsync(core.Both, id, "hold", new { version = await VersionAsync(id), reason = "Parts" });
        api.Clock.Advance(TimeSpan.FromMinutes(60));
        await StepAsync(core.Both, id, "resume");
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        await SubmitAsync(id, "New seal.");

        // The person plans in the other site only, and did the work.
        var own = await core.Both.PostAsync($"work-orders/{id}/close", new { version = await VersionAsync(id) });
        Assert.Equal(Forbidden, own.Refusal);

        await StepAsync(core.Admin, id, "return", new { version = await VersionAsync(id), reason = "It still leaks." });
        await StepAsync(core.Both, id, "resume");
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        await SubmitAsync(id, "New seal and new bearing.");
        var closed = await StepAsync(core.Admin, id, "close");
        Assert.Equal("Closed", closed.GetProperty("status").GetString());
        Assert.Equal("New seal and new bearing.", closed.GetProperty("solution").GetString());
        var (history, times) = (await RowsAsync($"work-orders/{id}/history"), await RowsAsync($"work-orders/{id}/time-entries"));
        Assert.Equal([5, 10, 25], times.Select(MinutesOf));

        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var reopened = await StepAsync(
            core.Admin, id, "reopen", new { version = await VersionAsync(id), reason = "It drips again." });

        Assert.Equal("Assigned", reopened.GetProperty("status").GetString());
        Assert.Equal(core.BothMember, reopened.GetProperty("assignee").GetProperty("id").GetGuid());
        Assert.Equal(closed.GetProperty("number").GetString(), reopened.GetProperty("number").GetString());
        var later = await RowsAsync($"work-orders/{id}/history");
        Assert.True(later.Count > history.Count);
        Assert.Equal(history, later.TakeLast(history.Count));
        Assert.Equal(times, await RowsAsync($"work-orders/{id}/time-entries"));

        // The asset names what happened to its work. Whether it runs again is decided by a person.
        Assert.Equal(
            ["asset.work_reopened", "asset.work_closed"],
            (await RowsAsync($"assets/{core.Asset}/history")).Take(2).Select(ActionOf));
        Assert.Equal(
            "Down", (await core.Admin.ReadAsync($"assets/{core.Asset}")).GetProperty("operatingStatus").GetString());
    }

    /// <summary>The bodies are written out, because a client that is already in use does not change with the code.</summary>
    [Fact]
    public async Task AnOldClientSendsWhatItAlwaysSentAndUnderstandsTheAnswers()
    {
        var baseline = await BaselineContract.ReadAsync(Token);
        var work = await SendAsync(core.Admin, "work-orders", "work-orders", $$"""
            {"facilityId":"{{core.SecondSite}}","locationId":null,"assetId":"{{core.Asset}}","categoryId":null,
            "workTypeId":"{{core.WorkType}}","priority":"High","title":"Pump is loud","description":"It hums.","dueAt":null,
            "estimateMinutes":30,"remindAt":null,
            "assignment":{"assigneeId":null,"teamId":"{{core.SecondTeam}}","departmentId":null} }
            """);
        var id = work.Id;
        await StepAsOldAsync(core.Both, "claim");
        await StepAsOldAsync(core.Both, "view");
        await StepAsOldAsync(core.Both, "start");
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        await StepAsOldAsync(core.Both, "hold", """ "reason":"Parts","note":null, """);
        await StepAsOldAsync(core.Both, "resume");
        await StepAsOldAsync(core.Both, "submit", """ "solution":"New bearing","closureCodeId":null, """);
        await StepAsOldAsync(core.Admin, "return", """ "reason":"Show the bearing", """);
        await StepAsOldAsync(core.Both, "submit", """ "solution":"New bearing","closureCodeId":null, """);
        await StepAsOldAsync(core.Admin, "close");
        await StepAsOldAsync(core.Admin, "reopen", """ "reason":"It hums again", """);

        baseline.AssertUnderstandsAccess(await core.Admin.GetAsync("access"));
        foreach (var list in new[]
        {
            "locations/tree", "members", "teams", "asset-categories", "assets", "work-types", "request-categories",
            "work-orders", "work-orders/summary", "approvals", "activities", "dashboard", "reports/work-orders",
        })
        {
            baseline.AssertUnderstands("get", list, await core.Admin.GetAsync(list));
        }

        baseline.AssertUnderstands("get", "requests/mine", await core.Requester.GetAsync("requests/mine"));
        foreach (var part in new[] { "", "/history", "/time-entries", "/recurrence" })
        {
            baseline.AssertUnderstands("get", $"work-orders/{{id}}{part}", await core.Both.GetAsync($"work-orders/{id}{part}"));
        }

        baseline.AssertUnderstands("get", "assets/{id}", await core.Admin.GetAsync($"assets/{core.Asset}"));

        async Task StepAsOldAsync(OrganizationClient client, string step, string fields = "") => work = await SendAsync(
            client, $"work-orders/{id}/{step}", $"work-orders/{{id}}/{step}", $$"""{ {{fields}} "version":{{work.Version}} }""");

        async Task<Answer> SendAsync(OrganizationClient client, string path, string template, string body)
        {
            var answer = await client.PostAsync(path, JsonSerializer.Deserialize<JsonElement>(body));
            baseline.AssertUnderstands("post", template, answer);
            return answer;
        }
    }

    private static async Task AssertSeesOnlyAsync(CoreScenario own, CoreScenario foreign)
    {
        var seen = "";
        foreach (var list in new[]
        {
            "access", "locations", "locations/tree", "members", "departments", "teams", "asset-categories", "assets",
            "assets/critical", "work-types", "request-categories", "work-orders", "work-orders/summary", "approvals",
            "activities", "dashboard", "reports/work-orders",
        })
        {
            seen += (await own.Admin.ReadAsync(list)).GetRawText();
        }

        AssertNames(own.Records, foreign.Records, seen);

        // The person is a member of both organizations, with the same account.
        var work = (await own.Both.ReadAsync("work-orders")).GetRawText();
        var assets = (await own.Both.ReadAsync("assets")).GetRawText();
        AssertNames([own.Work, own.Asset], foreign.Records, work + assets);

        foreach (var client in new[] { own.Admin, own.Both })
        {
            Assert.Equal(NotFound, (await client.GetAsync($"work-orders/{foreign.Work}")).Refusal);
            Assert.Equal(NotFound, (await client.GetAsync($"assets/{foreign.Asset}")).Refusal);
        }

        Assert.Equal(NotFound, (await own.Both.PostAsync($"work-orders/{foreign.Work}/claim", new { version = 1 })).Refusal);
    }

    private static void AssertNames(IEnumerable<Guid> own, IEnumerable<Guid> foreign, string seen)
    {
        Assert.All(own, id => Assert.Contains($"{id}", seen, StringComparison.Ordinal));
        Assert.All(foreign, id => Assert.DoesNotContain($"{id}", seen, StringComparison.Ordinal));
    }

    private async Task<JsonElement> SubmitAsync(Guid id, string solution) =>
        await StepAsync(core.Both, id, "submit", new { version = await VersionAsync(id), solution });

    private async Task<JsonElement> StepAsync(OrganizationClient client, Guid id, string step, object? body = null)
    {
        var answer = await client.PostAsync($"work-orders/{id}/{step}", body ?? new { version = await VersionAsync(id) });
        Assert.True(answer.Status == HttpStatusCode.OK, $"{step}: {answer.Status} {answer.Body}");
        return answer.Body;
    }

    private async Task<int> VersionAsync(Guid id) => (int)(await core.Organization.ExecuteAsync(
        "SELECT version FROM org.work_orders WHERE id = $1", id))!;

    private async Task<IReadOnlyList<string>> RowsAsync(string path) =>
        [.. (await core.Admin.ReadAsync($"{path}?pageSize=100")).GetProperty("items").EnumerateArray().Select(row => row.GetRawText())];

    private static int MinutesOf(string row) => JsonSerializer.Deserialize<JsonElement>(row).GetProperty("minutes").GetInt32();

    private static string? ActionOf(string row) => JsonSerializer.Deserialize<JsonElement>(row).GetProperty("action").GetString();
}
