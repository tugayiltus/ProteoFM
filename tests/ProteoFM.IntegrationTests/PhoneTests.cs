using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sms;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(SendsMail))]
[Collection(nameof(RunsAlone))]
public sealed partial class PhoneTests(DatabaseFixture database, MailFixture mail) : IAsyncLifetime
{
    private const string Phone = "/api/v1/profile/phone";
    private const string Confirm = "/api/v1/profile/phone/confirm";
    private const string Events = "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = $2";
    private const string Members = "SELECT count(*) FROM identity.memberships WHERE tenant_id = $1";
    private const string Tries = "SELECT max(tries) FROM identity.phone_codes WHERE tenant_id = $1";
    private const string FullNumber = "number";
    private const string FullLink = "link";
    private const string FullOrganization = "organization";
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
    private ServiceProvider worker = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys) { Settings = TestAdapter };
        organization = await TestOrganization.CreateAsync(database);
        admin = await api.SignInAsync(organization);
        client = new OrganizationClient(admin, organization);
        logs.Listen(api.Services);
        worker = CreateWorker();
        logs.Listen(worker);
    }

    public async ValueTask DisposeAsync()
    {
        await worker.DisposeAsync();
        admin.Dispose();
        await api.DisposeAsync();
        logs.Dispose();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task AnOldOrUsedCodeIsRefused()
    {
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
        var phone = CreatePhone();

        var asked = await Task.WhenAll(ChangeAsync(phone), ChangeAsync(phone));
        var code = await ReadCodeAsync(phone, 1);
        var confirmed = await Task.WhenAll(ConfirmAsync(code), ConfirmAsync(code));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], asked.Select(answer => answer.Status).Order());
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.BadRequest], confirmed.Select(answer => answer.Status).Order());
    }

    [Fact]
    public async Task WrongTriesAtTheSameTimeAllCount()
    {
        var phone = CreatePhone();
        await ChangeAsync(phone);
        var code = await ReadCodeAsync(phone, 1);

        var wrong = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ConfirmAsync(Other(code))));
        var right = await ConfirmAsync(code);

        Assert.All(wrong.Append(right), answer => Assert.Equal(Wrong, answer.Refusal));
        Assert.Equal(5, await organization.ExecuteAsync(Tries, organization.Id));
    }

    [Fact]
    public async Task TheCodeOfAGuestCountsOnceAtTheSameTime()
    {
        var phone = CreatePhone();
        using var guest = api.CreateBrowser();
        var (_, proof) = await ProveAsync(guest, $"guest@{organization.Slug}.test");
        await AskAsync(guest, proof, phone);
        var tried = await ReadCodeAsync(phone, 1);

        var wrong = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => FileAsync(guest, proof, phone, Other(tried))));
        var worthless = await FileAsync(guest, proof, phone, tried);
        var tries = await organization.ExecuteAsync(Tries, organization.Id);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await AskAsync(guest, proof, phone);
        var code = await ReadCodeAsync(phone, 2);
        var filed = await Task.WhenAll(FileAsync(guest, proof, phone, code), FileAsync(guest, proof, phone, code));

        Assert.All(wrong.Append(worthless), answer => Assert.Equal(Wrong, answer.Refusal));
        Assert.Equal(5, tries);
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.BadRequest], filed.Select(answer => answer.Status).Order());
        Assert.Single(await ListAsync("join-requests"));
    }

    [Theory]
    [InlineData(FullNumber)]
    [InlineData(FullLink)]
    [InlineData(FullOrganization)]
    public async Task AGuestDoesNotLearnAboutALimitOfOthers(string full)
    {
        var (free, held) = (CreatePhone(), CreatePhone());
        var (one, two) = ($"one@{organization.Slug}.test", $"two@{organization.Slug}.test");
        using var guest = api.CreateBrowser();
        var (_, first) = await ProveAsync(guest, one);
        var (link, second) = await ProveAsync(guest, two);

        var sent = await AskOftenAsync(first, free);
        await (full switch
        {
            FullNumber => FillNumberAsync(held),
            FullLink => FillLinkAsync(link.GetProperty("id").GetGuid(), 100),
            _ => FillOrganizationAsync(200),
        });
        var quiet = await AskOftenAsync(second, held);

        (HttpStatusCode, string?) none = (HttpStatusCode.NoContent, null);
        Assert.Equal([none, TooSoon, Wrong, none, none, none, none, Limited], sent);
        Assert.Equal(sent, quiet);
        Assert.Equal(5L, await organization.ExecuteAsync(Events, organization.Id, "phone.code_requested"));
        Assert.Equal(5L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1 AND phone IS NULL AND join_link_id IS NULL",
            organization.Id));

        async Task<List<(HttpStatusCode, string?)>> AskOftenAsync(string proof, string phone)
        {
            List<(HttpStatusCode, string?)> answers =
            [
                RefusalOf(await AskAsync(guest, proof, phone)),
                RefusalOf(await AskAsync(guest, proof, phone)),
                RefusalOf(await FileAsync(guest, proof, phone, "no code")),
            ];
            for (var message = 0; message < 5; message++)
            {
                api.Clock.Advance(TimeSpan.FromMinutes(1));
                answers.Add(RefusalOf(await AskAsync(guest, proof, phone)));
            }

            return answers;
        }

        static (HttpStatusCode, string?) RefusalOf(Answer answer) =>
            answer.Status == HttpStatusCode.NoContent ? (answer.Status, null) : answer.Refusal;
    }

    [Fact]
    public async Task ANewProofGivesNoNewMessages()
    {
        var email = $"guest@{organization.Slug}.test";
        var phone = CreatePhone();
        using var guest = api.CreateBrowser();
        var (_, link) = await CreateLinkAsync();
        var first = await ProveAsync(guest, link, email, 1);
        api.Clock.Advance(TimeSpan.FromMinutes(5));
        var asked = await AskAsync(guest, first, phone);
        var code = await ReadCodeAsync(phone, 1);
        var second = await ProveAsync(guest, link, email, 2);

        var early = await AskAsync(guest, second, CreatePhone());
        var ofBefore = await FileAsync(guest, second, phone, code);
        var more = new List<Answer>();
        for (var message = 0; message < 4; message++)
        {
            api.Clock.Advance(TimeSpan.FromMinutes(1));
            more.Add(await AskAsync(guest, second, CreatePhone()));
        }

        api.Clock.Advance(TimeSpan.FromMinutes(5));
        var third = await ProveAsync(guest, link, email, 3);
        var limited = await AskAsync(guest, third, CreatePhone());

        Assert.All(more.Prepend(asked), answer => Assert.Equal(HttpStatusCode.NoContent, answer.Status));
        Assert.Equal([TooSoon, Wrong, Limited], [early.Refusal, ofBefore.Refusal, limited.Refusal]);
        Assert.Equal(5L, await organization.ExecuteAsync(Events, organization.Id, "phone.code_requested"));
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.phone_codes c WHERE tenant_id = $1 AND position($2 in lower(c::text)) > 0",
            organization.Id, email));
    }

    [Fact]
    public async Task AMemberDoesNotLearnThatANumberIsFull()
    {
        var (phone, recent) = (CreatePhone(), CreatePhone());
        await FillNumberAsync(phone);

        var full = await ChangeAsync(phone);
        var early = await ChangeAsync(phone);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        await InviteAsync(recent);
        var next = await ChangeAsync(recent);

        Assert.Equal((phone, false), StateOf(full));
        Assert.Equal(TooSoon, early.Refusal);
        Assert.Equal((recent, false), StateOf(next));
        Assert.Equal(0L, await organization.ExecuteAsync(Events, organization.Id, "phone.code_requested"));
    }

    [Fact]
    public async Task ALinkGivesAHundredMessagesADay()
    {
        using var guest = api.CreateBrowser();
        var (created, code) = await CreateLinkAsync();
        var link = created.GetProperty("id").GetGuid();
        var first = await ProveAsync(guest, code, $"one@{organization.Slug}.test", 1);
        var second = await ProveAsync(guest, code, $"two@{organization.Slug}.test", 1);
        await FillLinkAsync(link, 99);

        await AskAsync(guest, first, CreatePhone());
        var last = await organization.ExecuteAsync(Events, organization.Id, "phone.code_requested");
        await AskAsync(guest, second, CreatePhone());

        Assert.Equal(1L, last);
        Assert.Equal(1L, await organization.ExecuteAsync(Events, organization.Id, "phone.code_requested"));
        Assert.Equal(100L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1 AND join_link_id = $2", organization.Id, link));
    }

    [Fact]
    public async Task AnOrganizationCausesTwoHundredMessagesADay()
    {
        await FillOrganizationAsync(199);

        var last = await InviteAsync(CreatePhone());
        var invited = await InviteAsync(CreatePhone());
        var changed = await ChangeAsync(CreatePhone());

        Assert.Equal(HttpStatusCode.Created, last.Status);
        Assert.Equal([Limited, Limited], [invited.Refusal, changed.Refusal]);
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
        var phone = CreatePhone();
        var email = $"new@{organization.Slug}.test";
        await InviteAsync(phone);
        var code = await ReadInvitationAsync(phone, 1);
        using var guest = api.CreateBrowser();

        var direct = await AcceptAsync(guest, code);
        var given = await GiveAddressAsync(guest, code, email);
        var early = await GiveAddressAsync(guest, code, email);
        var mailed = (await ReceiveAsync(email, 1))[0].ReadLink("/invitations/accept")["code"];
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
        var (phone, unanswered) = (CreatePhone(), CreatePhone());
        var email = $"new@{organization.Slug}.test";
        var invitation = await InviteAsync(phone);
        var other = await InviteAsync(unanswered);
        var code = await ReadInvitationAsync(phone, 1);
        var otherCode = await ReadInvitationAsync(unanswered, 1);
        using var guest = api.CreateBrowser();
        await GiveAddressAsync(guest, code, email);
        var mailed = (await ReceiveAsync(email, 1))[0].ReadLink("/invitations/accept")["code"];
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
    public async Task APausedInstallationSendsNoTextMessage()
    {
        var own = CreatePhone();
        var invited = CreatePhone();
        await ChangeAsync(own);
        Assert.Equal(HttpStatusCode.Created, (await InviteAsync(invited)).Status);
        await using var paused = CreateWorker(new KeyValuePair<string, string?>("Outbound:Paused", "true"));

        await DrainAsync(paused);

        Assert.Equal(2L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND processed_at IS NULL AND attempts = 0 "
            + "AND type IN ('phone.code_requested', 'invitation.sms_requested')", organization.Id));
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT (SELECT count(*) FROM identity.phone_codes WHERE tenant_id = $1 AND code_hash IS NOT NULL) "
            + "+ (SELECT count(*) FROM identity.invitations WHERE tenant_id = $1 AND phone_code_hash IS NOT NULL)",
            organization.Id));

        // Both were due: without the pause, each of them goes out once.
        await ReadCodeAsync(own, 1);
        await ReadInvitationAsync(invited, 1);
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
        var byPhone = await quietClient.PostAsync("invitations", new { email = string.Empty, phone = CreatePhone(), grants });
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
        new { email = string.Empty, phone, grants = new[] { new { role = "Requester", facilityId = organization.FacilityId } } });

    private async Task<List<JsonElement>> ListAsync(string path) =>
        [.. (await client.ReadAsync(path)).GetProperty("items").EnumerateArray()];

    /// <summary>Opens a link and proves an address with it.</summary>
    private async Task<(JsonElement Link, string Proof)> ProveAsync(BrowserClient guest, string email)
    {
        var (link, code) = await CreateLinkAsync();
        return (link, await ProveAsync(guest, code, email, 1));
    }

    /// <summary>Proves an address and returns the code of its newest mail.</summary>
    private async Task<string> ProveAsync(BrowserClient guest, string code, string email, int count)
    {
        await SendAsync(guest, "join/account", new { code, email });
        return (await ReceiveAsync(email, count))[0].ReadLink("/join/request")["code"];
    }

    private async Task<(JsonElement Link, string Code)> CreateLinkAsync()
    {
        var created = await client.PostAsync(
            "join-links", new { facilityId = organization.FacilityId, role = "Requester", validDays = 7, maxUses = 10 });
        return (created.Body.GetProperty("link"), Text(created.Body, "address")!.Split("/join#code=")[1]);
    }

    private static Task<Answer> AskAsync(BrowserClient guest, string proof, string phone) =>
        SendAsync(guest, "join/phone-code", new { code = proof, phone });

    private static Task<Answer> FileAsync(BrowserClient guest, string proof, string phone, string? phoneCode) => SendAsync(
        guest, "join/request", new { code = proof, displayName = "Guest", TestOrganization.Password, phone, phoneCode });

    /// <summary>Writes the messages of others that went to a number an hour ago, as many as the number can get.</summary>
    private async Task FillNumberAsync(string phone) => await organization.ExecuteAsync(
        "INSERT INTO identity.phone_codes (tenant_id, id, subject_id, phone, tries, created_at, expires_at) "
        + "SELECT $1, gen_random_uuid(), gen_random_uuid(), $2, 0, now() - interval '1 hour', now() "
        + "FROM generate_series(1, 5)", organization.Id, phone);

    private async Task FillLinkAsync(Guid link, int count) => await organization.ExecuteAsync(
        "INSERT INTO identity.phone_codes (tenant_id, id, subject_id, join_link_id, phone, tries, created_at, expires_at) "
        + "SELECT $1, gen_random_uuid(), gen_random_uuid(), $2, '+1202555' || to_char(number, 'FM0000'), 0, "
        + "now() - interval '1 hour', now() FROM generate_series(1, $3) AS number", organization.Id, link, count);

    private async Task FillOrganizationAsync(int count) => await organization.ExecuteAsync(
        "INSERT INTO platform.audit_events (tenant_id, id, action, subject_type, subject_id, details, occurred_at) "
        + "SELECT $1, gen_random_uuid(), 'phone.code_requested', 'phone_code', gen_random_uuid(), '{}', "
        + "now() - interval '1 hour' FROM generate_series(1, $2)", organization.Id, count);

    private async Task<string> ReadCodeAsync(string phone, int count) =>
        Code.Match((await ReceiveAsync(TestSmsSender.AddressOf(phone), count))[0].Text).Value;

    private async Task<string> ReadInvitationAsync(string phone, int count) =>
        (await ReceiveAsync(TestSmsSender.AddressOf(phone), count))[0].ReadLink("/invitations/phone")["code"];

    /// <summary>Neither the log nor a row that stays may hold the number or a code.</summary>
    private async Task AssertNothingLeakedAsync(string phone, params string[] codes)
    {
        await DrainAsync(worker);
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

    /// <summary>Lets the worker do what is due, and returns the messages to an address, newest first.</summary>
    private async Task<IReadOnlyList<Mail>> ReceiveAsync(string address, int count)
    {
        await DrainAsync(worker);
        return await mail.WaitAsync(address, count);
    }

    private static async Task DrainAsync(ServiceProvider worker)
    {
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }

    /// <summary>
    /// A worker with the clock of the API. With a clock of its own it would hold back every message that the API writes
    /// after a test has moved the time, because an event is due only from the time at which it was written.
    /// </summary>
    private ServiceProvider CreateWorker(params KeyValuePair<string, string?>[] more)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            [.. database.WorkerSettings, .. mail.Settings, .. TestAdapter, new("DataProtection:KeysPath", keys), .. more]).Build();
        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddLogging()
            .AddSingleton<TimeProvider>(api.Clock)
            .AddProteoModules()
            .AddSharedKeys(configuration)
            .AddFileStorage()
            .AddOutboxProcessing()
            .BuildServiceProvider(validateScopes: true);
    }
}
