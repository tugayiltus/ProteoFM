using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What people without an account send, and what they learn about it.</summary>
public sealed class GuestRequestTests(DatabaseFixture database) : GuestTestBase(database)
{
    private const string Note = "Only the organization reads this";
    private const string Message = "Words of the staff";
    private const string NewTitle = "Title of the planner";

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Guests:MostRequestsPerLink"] = "2",
        ["Guests:MostRequestsPerDay"] = "3",
        ["Guests:RequestsPerHour"] = "8",
    };

    [Fact]
    public async Task TheSameRequestSentAgainMakesOneWork()
    {
        var link = await OpenLinkAsync();
        var key = NewSendKey();

        // A browser has its cookie from the first answer. Without it, requests at the same moment get a cookie each.
        await Guest.GetJsonAsync("/api/v1/antiforgery");
        var sent = await Task.WhenAll(
            SendAsGuestAsync(link.Code, key), SendAsGuestAsync(link.Code, key), SendAsGuestAsync(link.Code, key));
        var changed = await SendAsGuestAsync(link.Code, key, title: "Another title");
        await RevokeAsync(link);
        var late = await SendAsGuestAsync(link.Code, key);

        Assert.All(sent, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Single(sent.Append(late).Select(answer => TextOf(answer.Body, "trackingKey")).Distinct());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "idempotency.mismatch"), changed.Refusal);
        Assert.Equal(1, await CountRequestsAsync());
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.guest_requests WHERE tenant_id = $1", Organization.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0123456789abcdef")]
    [InlineData("zz")]
    public async Task ARequestNeedsTheKeyOfItsBrowser(string? key)
    {
        var link = await OpenLinkAsync();

        var refused = await CallAsync(Guest, string.Empty, new
        {
            code = link.Code,
            sendKey = key,
            definitionVersionId = ServiceVersion,
            title = "Lift",
            description = Words,
        });

        Assert.Equal("not_supported", CodeOf(refused, "sendKey"));
    }

    [Fact]
    public async Task AGuessedNumberOrIdentifierOpensNothing()
    {
        var link = await OpenLinkAsync();
        var sent = await SendAsGuestAsync(link.Code);
        var id = await OnlyRequestAsync();
        var work = await Admin.ReadAsync($"work-orders/{id}");
        var guest = await Organization.ExecuteAsync("SELECT id FROM org.guest_requests WHERE work_order_id = $1", id);

        string?[] guesses = [TextOf(work, "number"), $"{id}", $"{guest}", link.Code, "1", new('A', 64), string.Empty, null];
        foreach (var guess in guesses)
        {
            Assert.Equal(UnknownKey, (await StatusAsync(guess)).Refusal);
        }

        Assert.Equal(["status", "trackingKey"], NamesOf(sent.Body));
        Assert.DoesNotContain(TextOf(work, "number")!, sent.Body.GetRawText(), StringComparison.Ordinal);
        using var mine = await Guest.GetAsync($"/api/v1/orgs/{Organization.Id}/requests/mine/{id}");
        using var direct = await Guest.GetAsync($"/api/v1/orgs/{Organization.Id}/work-orders/{id}");
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (mine.StatusCode, direct.StatusCode));
    }

    [Fact]
    public async Task TheStatusHoldsOnlyTheStateAndTheOwnWords()
    {
        var link = await OpenLinkAsync();
        var key = await SentAsync(link.Code);
        var id = await OnlyRequestAsync();
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = $2 WHERE id = $1", id, NewTitle);
        await ActAsync(Admin, id, "reject", version => new { version, reason = Message, internalNote = Note });

        var status = await StatusAsync(key);

        var text = status.Body.GetRawText();
        Assert.Equal(["createdAt", "description", "serviceTitle", "status", "title"], NamesOf(status.Body));
        Assert.Equal(
            ("Rejected", "Lift", Words, "Report a fault"),
            (TextOf(status.Body, "status"), TextOf(status.Body, "title"), TextOf(status.Body, "description"),
                TextOf(status.Body, "serviceTitle")));
        Assert.DoesNotContain(Note, text, StringComparison.Ordinal);
        Assert.DoesNotContain(Message, text, StringComparison.Ordinal);
        Assert.DoesNotContain(NewTitle, text, StringComparison.Ordinal);
        Assert.DoesNotContain($"{id}", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND position($2 in payload::text) > 0) "
            + "+ (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND position($2 in details::text) > 0)",
            Organization.Id, key));
    }

    [Fact]
    public async Task ARequestOfAGuestGoesThroughTheRulesAndTheApprovals()
    {
        var approver = await SignInAsync("approver", Role.Planner);
        var team = await CreateTeamAsync();
        await PublishRulesAsync(Rule(new { categoryId = Category }, team, approvers: [Approver(approver.Member)]));
        var link = await OpenLinkAsync();

        var key = await SentAsync(link.Code);
        var id = await OnlyRequestAsync();
        var waiting = Assert.Single(ItemsOf(await approver.Client.ReadAsync("approvals")));
        var asked = await CountQuestionsAsync(await ApprovalStepAsync(id, 1), approver.Member);
        var step = await DecideStepAsync(approver.Client, id, 1, "approve");
        var approved = await ApproveAsync(Admin, id, team);
        var status = await StatusAsync(key);
        var details = await Admin.ReadAsync($"work-orders/{id}");

        Assert.True(waiting.GetProperty("isGuest").GetBoolean());
        Assert.Equal(1, asked);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (step.Status, approved.Status));
        Assert.Equal("Accepted", TextOf(status.Body, "status"));
        Assert.True(details.GetProperty("isGuest").GetBoolean());
        Assert.Null(TextOf(details, "createdByName"));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE subject_id = $1 AND action = 'request.created' "
            + "AND actor_user_id IS NULL", id));
    }

    [Fact]
    public async Task AGuestChangesNothingForThePortal()
    {
        var link = await OpenLinkAsync();
        await SentAsync(link.Code);
        var guest = await OnlyRequestAsync();

        var own = await AskAsync(Requester.Client, ServiceVersion, []);
        var mine = Assert.Single(ItemsOf(await Requester.Client.ReadAsync("requests/mine")));
        var details = await Admin.ReadAsync($"work-orders/{own.Id}");

        Assert.Equal(HttpStatusCode.Created, own.Status);
        Assert.Equal(own.Id, mine.GetProperty("id").GetGuid());
        Assert.Equal(NotFound, (await Requester.Client.GetAsync($"requests/mine/{guest}")).Refusal);
        Assert.False(details.GetProperty("isGuest").GetBoolean());
    }

    [Fact]
    public async Task OnlyTheServicesOfTheLinkTakeARequest()
    {
        var form = FormOf(TextField(Guid.NewGuid(), Label, isRequired: false));
        var other = await VersionOfAsync(await AddServiceAsync("Not in the link", form, await AddCategoryAsync("Cleaning")));
        var link = await OpenLinkAsync();

        Assert.Equal(WrongTarget, (await SendAsGuestAsync(link.Code, version: other)).Refusal);
        Assert.Equal(WrongTarget, (await SendAsGuestAsync(link.Code, version: Guid.NewGuid())).Refusal);
        Assert.Equal(0, await CountRequestsAsync());
    }

    [Fact]
    public async Task ALinkAndAnOrganizationTakeALimitedNumberOfRequests()
    {
        var first = await OpenLinkAsync();
        var second = await OpenLinkAsync();
        await SentAsync(first.Code);
        await SentAsync(first.Code);

        var full = await SendAsGuestAsync(first.Code);
        await SentAsync(second.Code);
        var day = await SendAsGuestAsync(second.Code);
        Api.Clock.Advance(TimeSpan.FromHours(24));
        await SentAsync(first.Code);

        Assert.Equal((LimitReached, LimitReached), (full.Refusal, day.Refusal));
        Assert.Equal(4, await CountRequestsAsync());
    }

    [Fact]
    public async Task OneAddressSendsALimitedNumberOfRequests()
    {
        using var neighbour = Api.CreateBrowser();
        Guest.ForwardedFor = "192.0.2.10";
        neighbour.ForwardedFor = "192.0.2.11";
        var codes = new List<HttpStatusCode>();
        for (var number = 0; number < 9; number++)
        {
            codes.Add((await SendAsGuestAsync("unknown")).Status);
        }

        Assert.All(codes.Take(8), code => Assert.Equal(HttpStatusCode.BadRequest, code));
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
        Assert.Equal(InvalidLink, (await SendAsGuestAsync("unknown", browser: neighbour)).Refusal);
    }
}
