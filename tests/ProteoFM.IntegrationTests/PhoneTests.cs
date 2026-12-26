using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Sms;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(SendsMail))]
public sealed partial class PhoneTests(DatabaseFixture database, MailFixture mail) : IAsyncLifetime
{
    private const string Phone = "/api/v1/profile/phone";
    private const string Confirm = "/api/v1/profile/phone/confirm";
    private const string Events = "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = $2";
    private const string Members = "SELECT count(*) FROM identity.memberships WHERE tenant_id = $1";
    private static readonly (HttpStatusCode, string?) Wrong = (HttpStatusCode.BadRequest, "phone.code_invalid");
    private static readonly (HttpStatusCode, string?) TooSoon = (HttpStatusCode.Conflict, "phone.too_soon");
    private static readonly (HttpStatusCode, string?) Limited = (HttpStatusCode.Conflict, "phone.limit");
    private static readonly (HttpStatusCode, string?) Closed = (HttpStatusCode.BadRequest, "invitation.invalid");
    private static readonly Dictionary<string, string?> TestAdapter = new() { ["Sms:Adapter"] = "Test" };

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private readonly LogRecorder logs = new();
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private BrowserClient admin = null!;
    private OrganizationClient client = null!;
    private IHost? worker;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys) { Settings = TestAdapter };
        organization = await TestOrganization.CreateAsync(database);
        admin = await api.SignInAsync(organization);
        client = new OrganizationClient(admin, organization);
        logs.Listen(api.Services);
    }

    public async ValueTask DisposeAsync()
    {
        worker?.Dispose();
        admin.Dispose();
        await api.DisposeAsync();
        logs.Dispose();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task AnOldOrUsedCodeIsRefused()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();

        var stored = await ChangeAsync(phone);
        var first = await ReadCodeAsync(phone, 1);
        var early = await ChangeAsync(phone);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await ChangeAsync(phone);
        var second = await ReadCodeAsync(phone, 2);
        var replaced = await ConfirmAsync(first);
        var confirmed = await ConfirmAsync($" {second} ");
        var used = await ConfirmAsync(second);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var same = await ChangeAsync(phone);
        var next = CreatePhone();
        var changed = await ChangeAsync(next);
        var ofBefore = await ConfirmAsync(second);
        var late = await ReadCodeAsync(next, 1);
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        var expired = await ConfirmAsync(late);

        Assert.Equal((phone, false), StateOf(stored));
        Assert.Equal(TooSoon, early.Refusal);
        Assert.Equal((phone, true), StateOf(confirmed));
        Assert.Equal((phone, true), StateOf(same));
        Assert.Equal((next, false), StateOf(changed));
        Assert.Equal([Wrong, Wrong, Wrong, Wrong],
            [replaced.Refusal, used.Refusal, ofBefore.Refusal, expired.Refusal]);
        Assert.Equal(3L, await organization.ExecuteAsync(Events, organization.Id, "phone.code_requested"));
    }

    [Fact]
    public async Task ACodeEndsAfterFiveWrongTries()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();
        await ChangeAsync(phone);
        var code = await ReadCodeAsync(phone, 1);

        var answers = new List<(HttpStatusCode, string?)>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            answers.Add((await ConfirmAsync(Other(code))).Refusal);
        }

        answers.Add((await ConfirmAsync(code)).Refusal);

        Assert.All(answers, answer => Assert.Equal(Wrong, answer));
        Assert.Equal((phone, false), StateOf(await OrganizationClient.AnswerAsync(admin.GetAsync(Phone))));
    }

    [Fact]
    public async Task OneCodeCountsOnceAtTheSameTime()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();

        var asked = await Task.WhenAll(ChangeAsync(phone), ChangeAsync(phone));
        var code = await ReadCodeAsync(phone, 1);
        var confirmed = await Task.WhenAll(ConfirmAsync(code), ConfirmAsync(code));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], asked.Select(answer => answer.Status).Order());
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], confirmed.Select(answer => answer.Status).Order());
    }

    [Fact]
    public async Task ANumberAndAPersonGetFiveMessagesADay()
    {
        var phone = CreatePhone();
        for (var message = 0; message < 5; message++)
        {
            Assert.Equal(HttpStatusCode.OK, (await ChangeAsync(phone)).Status);
            api.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var person = await ChangeAsync(CreatePhone());
        var number = await InviteAsync(phone);
        api.Clock.Advance(TimeSpan.FromDays(1));
        using var later = await api.SignInAsync(organization);
        var nextDay = await OrganizationClient.AnswerAsync(later.PutAsync(Phone, new { phone }));

        Assert.Equal([Limited, Limited], [person.Refusal, number.Refusal]);
        Assert.Equal(HttpStatusCode.OK, nextDay.Status);
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task DifferentSpellingsGiveOneInvitationAlsoAtTheSameTime()
    {
        var phone = CreatePhone();
        var spelled = $"00{phone[1..3]} (0{phone[3..6]}) {phone[6..9]}-{phone[9..]}";

        var answers = await Task.WhenAll(InviteAsync(phone), InviteAsync(spelled));
        var again = await InviteAsync($"{phone[..3]} {phone[3..]}");
        var listed = Assert.Single(await ListAsync("invitations"));
        var found = await client.ReadAsync($"invitations?search={phone[1..]}");

        var pending = (HttpStatusCode.Conflict, "invitation.pending");
        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(pending, Assert.Single(answers, answer => answer.Status != HttpStatusCode.Created).Refusal);
        Assert.Equal(pending, again.Refusal);
        Assert.Equal((phone, string.Empty), (Text(listed, "phone"), Text(listed, "email")));
        Assert.Single(found.GetProperty("items").EnumerateArray());
        Assert.Equal(1L, await organization.ExecuteAsync(Events, organization.Id, "invitation.sms_requested"));
    }

    [Fact]
    public async Task APersonInvitedByPhoneNamesAnAddressAndAcceptsThere()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();
        var email = $"new@{organization.Slug}.test";
        await InviteAsync(phone);
        var code = await ReadInvitationAsync(phone, 1);
        using var guest = api.CreateBrowser();

        var direct = await AcceptAsync(guest, code);
        var given = await GiveAddressAsync(guest, code, email);
        var early = await GiveAddressAsync(guest, code, email);
        var mailed = (await mail.WaitAsync(email, 1))[0].ReadLink("/invitations/accept")["code"];
        var before = await organization.ExecuteAsync(Members, organization.Id);
        var accepted = await AcceptAsync(guest, mailed);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var late = await GiveAddressAsync(guest, code, $"later@{organization.Slug}.test");

        Assert.Equal(HttpStatusCode.NoContent, given.Status);
        Assert.Equal([Closed, TooSoon, Closed], [direct.Refusal, early.Refusal, late.Refusal]);
        Assert.Equal(1L, before);
        Assert.Equal(HttpStatusCode.OK, accepted.Status);
        Assert.Equal(2L, await organization.ExecuteAsync(Members, organization.Id));
        await AssertNothingLeakedAsync(phone, code, mailed);
    }

    [Fact]
    public async Task AnAddressThatGetsNoMailCountsAsATry()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();
        var taken = $"taken@{organization.Slug}.test";
        await client.PostAsync("invitations", new
        {
            email = taken,
            grants = new[] { new { role = "Requester", facilityId = organization.FacilityId } },
        });
        await InviteAsync(phone);
        var code = await ReadInvitationAsync(phone, 1);
        using var guest = api.CreateBrowser();

        var answers = new List<Answer>();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            answers.Add(await GiveAddressAsync(guest, code, taken));
            Assert.Equal(TooSoon, (await GiveAddressAsync(guest, code, taken)).Refusal);
            api.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var limited = await GiveAddressAsync(guest, code, $"free@{organization.Slug}.test");

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NoContent, answer.Status));
        Assert.Equal(Limited, limited.Refusal);
        Assert.Equal(5L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'invitation.address_held'",
            organization.Id));
        Assert.Equal(1L, await organization.ExecuteAsync(Events, organization.Id, "invitation.mail_requested"));
        await AssertNothingLeakedAsync(phone, code, taken);
    }

    [Fact]
    public async Task TheAnswerDoesNotTellWhetherAnAddressIsInvited()
    {
        await StartWorkerAsync();
        var (one, two) = (CreatePhone(), CreatePhone());
        var taken = $"taken@{organization.Slug}.test";
        await client.PostAsync("invitations", new
        {
            email = taken,
            grants = new[] { new { role = "Requester", facilityId = organization.FacilityId } },
        });
        await InviteAsync(one);
        await InviteAsync(two);
        using var guest = api.CreateBrowser();

        var held = await AskAsync(one, taken);
        var sent = await AskAsync(two, $"free@{organization.Slug}.test");

        Assert.Equal((HttpStatusCode.NoContent, string.Empty), (held[0].Status, held[0].Body));
        Assert.Equal((HttpStatusCode.Conflict, true), (
            held[1].Status, held[1].Body.Contains("phone.too_soon", StringComparison.Ordinal)));
        Assert.Equal(sent, held);

        async Task<(HttpStatusCode Status, string Body, string Headers)[]> AskAsync(string phone, string email)
        {
            var code = await ReadInvitationAsync(phone, 1);
            return [await ReadAnswerAsync(code, email), await ReadAnswerAsync(code, email)];
        }

        async Task<(HttpStatusCode Status, string Body, string Headers)> ReadAnswerAsync(string code, string email)
        {
            using var response = await guest.PostAsync("/api/v1/invitations/address", new { code, email });
            var body = await response.Content.ReadAsStringAsync(Token);

            // Each request has its own trace. Nothing else may differ.
            return (response.StatusCode, TraceId.Replace(body, string.Empty),
                string.Join(' ', response.Headers.Select(header => header.Key).Order()));
        }
    }

    [Fact]
    public async Task AWithdrawnInvitationOrLinkGivesNoMembership()
    {
        await StartWorkerAsync();
        var (phone, unanswered) = (CreatePhone(), CreatePhone());
        var email = $"new@{organization.Slug}.test";
        var invitation = await InviteAsync(phone);
        var other = await InviteAsync(unanswered);
        var code = await ReadInvitationAsync(phone, 1);
        var otherCode = await ReadInvitationAsync(unanswered, 1);
        using var guest = api.CreateBrowser();
        await GiveAddressAsync(guest, code, email);
        var mailed = (await mail.WaitAsync(email, 1))[0].ReadLink("/invitations/accept")["code"];
        var current = (await ListAsync("invitations")).Single(row => row.GetProperty("id").GetGuid() == invitation.Id);
        await client.PostAsync($"invitations/{invitation.Id}/revoke", new { version = VersionOf(current) });
        await client.PostAsync($"invitations/{other.Id}/revoke", new { version = other.Version });
        var (link, proof) = await ProveAsync(guest, $"guest@{organization.Slug}.test");
        await client.PostAsync($"join-links/{link.GetProperty("id").GetGuid()}/revoke", new { version = VersionOf(link) });

        var accepted = await AcceptAsync(guest, mailed);
        var named = await GiveAddressAsync(guest, otherCode, $"another@{organization.Slug}.test");
        var asked = await SendAsync(guest, "join/phone-code", new { code = proof, phone });
        var filed = await SendAsync(guest, "join/request", new { code = proof, displayName = "Guest", TestOrganization.Password });

        Assert.Equal([Closed, Closed], [accepted.Refusal, named.Refusal]);
        var invalid = (HttpStatusCode.BadRequest, "join.invalid");
        Assert.Equal([invalid, invalid], [asked.Refusal, filed.Refusal]);
        Assert.Equal(1L, await organization.ExecuteAsync(Members, organization.Id));
        Assert.Empty(await ListAsync("join-requests"));
    }

    [Fact]
    public async Task AGuestConfirmsANumberAndStillWaitsForApproval()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();
        var email = $"guest@{organization.Slug}.test";
        using var guest = api.CreateBrowser();
        var (_, proof) = await ProveAsync(guest, email);

        var asked = await SendAsync(guest, "join/phone-code", new { code = proof, phone, language = "en" });
        var early = await SendAsync(guest, "join/phone-code", new { code = proof, phone });
        var code = await ReadCodeAsync(phone, 1);
        var without = await FileAsync(null);
        var wrong = await FileAsync(Other(code));
        var accounts = await CountAccountsAsync();
        var filed = await FileAsync(code);
        var again = await FileAsync(code);
        var request = Assert.Single(await ListAsync("join-requests"));

        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.NoContent], [asked.Status, filed.Status]);
        Assert.Equal([TooSoon, Wrong, Wrong, (HttpStatusCode.BadRequest, "join.invalid")],
            [early.Refusal, without.Refusal, wrong.Refusal, again.Refusal]);
        Assert.Equal(0L, accounts);
        Assert.Equal((email, phone, "Pending"), (Text(request, "email"), Text(request, "phone"), Text(request, "status")));
        Assert.Equal(1L, await organization.ExecuteAsync(Members, organization.Id));
        Assert.Equal(phone, await organization.ExecuteAsync(
            "SELECT phone_number FROM identity.users WHERE email = $1 AND phone_number_confirmed", email));
        await AssertNothingLeakedAsync(phone, code, proof);

        Task<Answer> FileAsync(string? phoneCode) => SendAsync(
            guest, "join/request", new { code = proof, displayName = "Guest", TestOrganization.Password, phone, phoneCode });

        async Task<object?> CountAccountsAsync() => await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.users WHERE email = $1", email);
    }

    [Fact]
    public async Task ANewMessageEndsTheInvitationBefore()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();
        var invitation = await InviteAsync(phone);
        var old = await ReadInvitationAsync(phone, 1);

        var early = await ResendAsync();
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var renewed = await ResendAsync();
        var current = await ReadInvitationAsync(phone, 2);
        using var guest = api.CreateBrowser();
        var stale = await GiveAddressAsync(guest, old, $"new@{organization.Slug}.test");
        api.Clock.Advance(TimeSpan.FromDays(7));
        var expired = await GiveAddressAsync(guest, current, $"new@{organization.Slug}.test");

        Assert.Equal(TooSoon, early.Refusal);
        Assert.Equal(HttpStatusCode.OK, renewed.Status);
        Assert.Equal([Closed, Closed], [stale.Refusal, expired.Refusal]);

        Task<Answer> ResendAsync() =>
            client.PostAsync($"invitations/{invitation.Id}/resend", new { version = invitation.Version });
    }

    [Fact]
    public async Task WithoutAnAdapterOnlyThePhoneIsMissing()
    {
        await using var quiet = new ApiHost(database, keys);
        using var browser = await quiet.SignInAsync(organization);
        var quietClient = new OrganizationClient(browser, organization);
        object[] grants = [new { role = "Requester", facilityId = organization.FacilityId }];

        var state = await browser.GetJsonAsync(Phone);
        var options = await quietClient.ReadAsync("invitations/options");
        var change = await OrganizationClient.AnswerAsync(browser.PutAsync(Phone, new { phone = CreatePhone() }));
        var byPhone = await quietClient.PostAsync("invitations", new { phone = CreatePhone(), grants });
        var byMail = await quietClient.PostAsync("invitations", new { email = $"new@{organization.Slug}.test", grants });

        Assert.False(state.GetProperty("isAvailable").GetBoolean());
        Assert.False(options.GetProperty("byPhone").GetBoolean());
        Assert.True((await client.ReadAsync("invitations/options")).GetProperty("byPhone").GetBoolean());
        var unavailable = (HttpStatusCode.Conflict, "phone.unavailable");
        Assert.Equal([unavailable, unavailable], [change.Refusal, byPhone.Refusal]);
        Assert.Equal(HttpStatusCode.Created, byMail.Status);
    }

    [Fact]
    public async Task ANumberNeedsItsCountryAndStandsAlone()
    {
        var local = await ChangeAsync("0532 123 45 67");
        var missing = await ChangeAsync(" ");
        var both = await client.PostAsync("invitations", new
        {
            email = $"new@{organization.Slug}.test",
            phone = CreatePhone(),
            grants = new[] { new { role = "Requester", facilityId = organization.FacilityId } },
        });

        Assert.All([local, missing, both], answer =>
        {
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), answer.Refusal);
            Assert.Equal(["phone"], answer.Fields);
        });
        Assert.Equal("phone_number", local.Body.GetProperty("errors").GetProperty("phone")[0].GetString());
    }

    [Fact]
    public async Task ARemovedNumberNeedsANewCode()
    {
        await StartWorkerAsync();
        var phone = CreatePhone();
        await ChangeAsync(phone);
        await ConfirmAsync(await ReadCodeAsync(phone, 1));

        var removed = await OrganizationClient.AnswerAsync(admin.DeleteAsync(Phone));
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var back = await ChangeAsync(phone);

        Assert.Equal(JsonValueKind.Null, removed.Body.GetProperty("number").ValueKind);
        Assert.Equal((phone, false), StateOf(back));
    }

    private static string CreatePhone() => $"+90500{RandomNumberGenerator.GetInt32(10_000_000):D7}";

    private static string Other(string code) =>
        ((int.Parse(code, CultureInfo.InvariantCulture) + 1) % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    private static (string? Number, bool IsConfirmed) StateOf(Answer answer) =>
        (Text(answer.Body, "number"), answer.Body.GetProperty("isConfirmed").GetBoolean());

    private static string? Text(JsonElement row, string name) => row.GetProperty(name).GetString();

    private static int VersionOf(JsonElement row) => row.GetProperty("version").GetInt32();

    private static Task<Answer> SendAsync(BrowserClient browser, string path, object body) =>
        OrganizationClient.AnswerAsync(browser.PostAsync($"/api/v1/{path}", body));

    private static Task<Answer> GiveAddressAsync(BrowserClient browser, string code, string email) =>
        SendAsync(browser, "invitations/address", new { code, email });

    private static Task<Answer> AcceptAsync(BrowserClient browser, string code) =>
        SendAsync(browser, "invitations/accept", new { code, displayName = "New Person", TestOrganization.Password });

    [GeneratedRegex(@"(?<!\d)\d{6}(?!\d)")]
    private static partial Regex Code { get; }

    [GeneratedRegex("\"traceId\":\"[^\"]*\"")]
    private static partial Regex TraceId { get; }

    private Task<Answer> ChangeAsync(string phone) =>
        OrganizationClient.AnswerAsync(admin.PutAsync(Phone, new { phone }));

    private Task<Answer> ConfirmAsync(string code) =>
        OrganizationClient.AnswerAsync(admin.PostAsync(Confirm, new { code }));

    private Task<Answer> InviteAsync(string phone) => client.PostAsync(
        "invitations",
        new { phone, grants = new[] { new { role = "Requester", facilityId = organization.FacilityId } } });

    private async Task<List<JsonElement>> ListAsync(string path) =>
        [.. (await client.ReadAsync(path)).GetProperty("items").EnumerateArray()];

    /// <summary>Opens a link and proves an address with it.</summary>
    private async Task<(JsonElement Link, string Proof)> ProveAsync(BrowserClient guest, string email)
    {
        var created = await client.PostAsync(
            "join-links", new { facilityId = organization.FacilityId, role = "Requester", validDays = 7, maxUses = 10 });
        var code = Text(created.Body, "address")!.Split("/join#code=")[1];
        await SendAsync(guest, "join/account", new { code, email });
        return (created.Body.GetProperty("link"), (await mail.WaitAsync(email, 1))[0].ReadLink("/join/request")["code"]);
    }

    private async Task<string> ReadCodeAsync(string phone, int count) =>
        Code.Match((await mail.WaitAsync(TestSmsSender.AddressOf(phone), count))[0].Text).Value;

    private async Task<string> ReadInvitationAsync(string phone, int count) =>
        (await mail.WaitAsync(TestSmsSender.AddressOf(phone), count))[0].ReadLink("/invitations/phone")["code"];

    /// <summary>Neither the log nor a row that stays may hold the number or a code.</summary>
    private async Task AssertNothingLeakedAsync(string phone, params string[] codes)
    {
        Assert.NotEmpty(logs.Lines);
        foreach (var secret in codes.Append(phone[1..]))
        {
            Assert.DoesNotContain(logs.Lines, line => Holds(line, secret));
            Assert.Equal(0L, await organization.ExecuteAsync(
                "SELECT (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 "
                + "AND position($2 in payload::text || type || coalesce(last_error, '')) > 0) "
                + "+ (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND position($2 in details::text) > 0)",
                organization.Id, secret));
        }
    }

    /// <summary>Six digits also occur inside of longer numbers and identifiers, so a code counts only on its own.</summary>
    private static bool Holds(string line, string secret) =>
        Regex.IsMatch(line, $"(?<![0-9a-zA-Z.]){secret}(?![0-9a-zA-Z])", RegexOptions.IgnoreCase);

    private async Task StartWorkerAsync()
    {
        var settings = database.WorkerSettings.Concat(mail.Settings).Concat(TestAdapter)
            .Append(new("DataProtection:KeysPath", keys));
        worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        logs.Listen(worker.Services);
        await worker.StartAsync(Token);
    }
}
