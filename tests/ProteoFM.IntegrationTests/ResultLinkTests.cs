using System.Net;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The links that show one result to one named person without an account.</summary>
public sealed class ResultLinkTests(DatabaseFixture database) : FindingTestBase(database)
{
    private const string CodeMark = "/guest/results#code=";
    private const string Recipient = "Quality of the customer";

    private static readonly (HttpStatusCode, string) Invalid = (HttpStatusCode.BadRequest, "result_link.invalid");

    [Fact]
    public async Task ARecipientReadsOneResultAndNothingElse()
    {
        var (inspection, finding) = await CriticalFindingAsync();
        await AssignFindingAsync(finding, Technician.Member);
        var link = await SharedAsync(inspection);

        var opened = await OpenAsync(link.Code);

        Assert.Equal(HttpStatusCode.OK, opened.Status);
        Assert.Equal(100, opened.Body.GetProperty("summary").GetProperty("completion").GetProperty("percent").GetInt32());
        Assert.True(opened.Body.GetProperty("hasCriticalFailure").GetBoolean());
        Assert.Equal("inspection.no_safety_decision", TextOf(opened.Body, "notice"));
        Assert.Equal(2, opened.Body.GetProperty("answers").GetArrayLength());
        Assert.Contains("Is the seal dry?", opened.Body.GetProperty("definition").GetRawText(), StringComparison.Ordinal);
        var found = Assert.Single(opened.Body.GetProperty("findings").EnumerateArray());
        Assert.Equal(["severity", "state", "title"], found.EnumerateObject().Select(field => field.Name).Order());
        Assert.DoesNotContain(Technician.Member.ToString(), opened.Body.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(finding.ToString(), opened.Body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARecipientPrintsThePageOfTheOrganization()
    {
        var link = await SharedAsync(await HandedInAsync());
        using var browser = Api.CreateBrowser();

        using var printed = await browser.PostAsync("/api/v1/guest/results/print", new { code = link.Code, language = "en" });
        var refused = await CallAsync("print", new { code = link.Code, language = "xx" });

        Assert.Equal(HttpStatusCode.OK, printed.StatusCode);
        Assert.True(printed.Headers.CacheControl?.NoStore);
        var content = await printed.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(content, 0, 8), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(["Print"], await OpeningsOfAsync(link.Id));
    }

    [Fact]
    public async Task AWithdrawnRecipientOpensNothing()
    {
        var inspection = await HandedInAsync();
        var kept = await SharedAsync(inspection);
        var withdrawn = await SharedAsync(inspection);
        Assert.Equal(HttpStatusCode.OK, (await OpenAsync(withdrawn.Code)).Status);

        var revoked = await RevokeAsync(Admin, withdrawn.Id, 1);

        Assert.Equal((HttpStatusCode.OK, "Revoked"), (revoked.Status, TextOf(revoked.Body, "status")));
        Assert.Equal(Invalid, (await OpenAsync(withdrawn.Code)).Refusal);
        Assert.Equal(Invalid, (await CallAsync("print", new { code = withdrawn.Code, language = "en" })).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await OpenAsync(kept.Code)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "result_link.closed"), (await RevokeAsync(Admin, withdrawn.Id, 2)).Refusal);
        Assert.Equal(Outdated, (await RevokeAsync(Admin, kept.Id, 2)).Refusal);
        Assert.Equal(["View"], await OpeningsOfAsync(withdrawn.Id));
    }

    /// <summary>An ended, an unknown and an empty code get the same answer, so nobody learns that a link existed.</summary>
    [Fact]
    public async Task AnEndedLinkLooksLikeAnUnknownOne()
    {
        var link = await SharedAsync(await HandedInAsync(), days: 2);

        await PassAsync(TimeSpan.FromDays(2));
        var ended = await OpenAsync(link.Code);
        var unknown = await OpenAsync(new string('A', 64));

        Assert.Equal(Invalid, ended.Refusal);
        Assert.Equal(Invalid, unknown.Refusal);
        Assert.Equal(Invalid, (await OpenAsync(null)).Refusal);
        Assert.Equal(
            ended.Body.EnumerateObject().Select(field => field.Name), unknown.Body.EnumerateObject().Select(field => field.Name));
    }

    [Fact]
    public async Task TheAddressIsShownOnceAndEachOpeningIsWrittenDown()
    {
        var inspection = await HandedInAsync();
        var created = await PostAsync(Admin, inspection, key: "one-result-link");
        var again = await PostAsync(Admin, inspection, key: "one-result-link");
        var code = TextOf(created.Body, "address")!.Split(CodeMark)[1];
        var id = created.Body.GetProperty("link").GetProperty("id").GetGuid();

        await OpenAsync(code);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));
        await OpenAsync(code);
        var listed = Assert.Single(ItemsOf(await Admin.ReadAsync($"{Inspections}/{inspection}/result-links")));

        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.Equal((Recipient, "Active"), (TextOf(listed, "recipientName"), TextOf(listed, "status")));
        Assert.Equal(2, listed.GetProperty("openings").GetInt32());
        Assert.Equal(Api.Clock.GetUtcNow(), listed.GetProperty("lastOpenedAt").GetDateTimeOffset());
        Assert.DoesNotContain(code, listed.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["View", "View"], await OpeningsOfAsync(id));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.result_links WHERE id = $1 AND code_hash = sha256(convert_to($2, 'UTF8'))", id, code));
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND position($2 in details::text) > 0",
            Organization.Id, code));
    }

    [Fact]
    public async Task OnlyAFinishedInspectionIsSharedAndOnlyByWhoPlans()
    {
        var open = await OwnAsync(await TwoQuestionsAsync());

        var early = await PostAsync(Admin, open);
        await HandInAsync(open);

        Assert.Equal((HttpStatusCode.Conflict, "result_link.not_handed_in"), early.Refusal);
        Assert.Equal(Forbidden, (await PostAsync(Technician.Client, open)).Refusal);
        Assert.Equal(Forbidden, (await Technician.Client.GetAsync($"{Inspections}/{open}/result-links")).Refusal);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(Planner.Client, open)).Status);
        Assert.Equal("not_supported", CodeOf(await PostAsync(Admin, open, days: 91), "validDays"));
        Assert.Equal("not_supported", CodeOf(await PostAsync(Admin, open, days: 0), "validDays"));
        Assert.Equal("not_supported", CodeOf(await PostAsync(Admin, open, email: "nobody"), "recipientEmail"));
    }

    /// <summary>The rule holds at the moment of the opening, not only when the link is made.</summary>
    [Fact]
    public async Task ResultsOfSensitiveWorkStayInside()
    {
        var category = await CategoryAsync();
        var procedure = await TwoQuestionsAsync();
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = procedure, number = 1 }), ("categoryId", category),
            ("assignment", new { assigneeId = Technician.Member }));
        await ActAsync(Technician.Client, work, "start");
        var inspection = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;
        await HandInAsync(inspection);
        var link = await SharedAsync(inspection);
        Assert.Equal(HttpStatusCode.OK, (await OpenAsync(link.Code)).Status);

        await HideAsync(category, Planner);

        Assert.Equal(Invalid, (await OpenAsync(link.Code)).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "result_link.sensitive"), (await PostAsync(Planner.Client, inspection)).Refusal);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(Admin, inspection)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await RevokeAsync(Admin, link.Id, 1)).Status);
        Assert.Equal(HttpStatusCode.OK, (await RevokeAsync(Planner.Client, link.Id, 1)).Status);
    }

    [Fact]
    public async Task APlannerOfAnotherFacilityReachesNoLink()
    {
        var link = await SharedAsync(await HandedInAsync());
        var site = await Admin.AddFacilityAsync("ANNEX");
        var other = await SignInAsync("annex", Role.Requester);
        await Organization.GrantAsync(other.Member, site, Role.Planner);

        Assert.Equal(HttpStatusCode.NotFound, (await RevokeAsync(other.Client, link.Id, 1)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync($"result-links/{link.Id}/openings")).Status);
    }

    private static Task<Answer> PostAsync(
        OrganizationClient person, Guid inspection, int days = 7, string email = "quality@customer.example.test",
        string? key = null) => person.PostAsync(
        $"{Inspections}/{inspection}/result-links",
        new { recipientName = Recipient, recipientEmail = email, validDays = days }, key);

    private static Task<Answer> RevokeAsync(OrganizationClient person, Guid id, int version) =>
        person.PostAsync($"result-links/{id}/revoke", new { version });

    private async Task<Guid> HandedInAsync()
    {
        var id = await OwnAsync(await TwoQuestionsAsync());
        await HandInAsync(id, isDry: true);
        return id;
    }

    private async Task<(Guid Id, string Code)> SharedAsync(Guid inspection, int days = 7)
    {
        var created = await PostAsync(Admin, inspection, days);
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return (
            created.Body.GetProperty("link").GetProperty("id").GetGuid(),
            TextOf(created.Body, "address")!.Split(CodeMark)[1]);
    }

    private async Task<Answer> CallAsync(string action, object body)
    {
        using var browser = Api.CreateBrowser();
        return await OrganizationClient.AnswerAsync(browser.PostAsync($"/api/v1/guest/results/{action}", body));
    }

    private Task<Answer> OpenAsync(string? code) => CallAsync("open", new { code });

    private async Task<IEnumerable<string?>> OpeningsOfAsync(Guid link) =>
        ItemsOf(await Admin.ReadAsync($"result-links/{link}/openings")).Select(row => TextOf(row, "kind"));
}
