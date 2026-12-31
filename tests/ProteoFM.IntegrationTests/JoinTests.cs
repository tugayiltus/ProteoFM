using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Worker;

namespace ProteoFM.IntegrationTests;

[Collection(nameof(SendsMail))]
public sealed class JoinTests(DatabaseFixture database, MailFixture mail) : IDisposable
{
    private const string Password = "another-long-pass-phrase";
    private static readonly (HttpStatusCode, string?) Invalid = (HttpStatusCode.BadRequest, "join.invalid");
    private static readonly (HttpStatusCode, string?) Done = (HttpStatusCode.NoContent, null);

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ANewPersonProvesTheAddressAndWaitsForApproval()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var worker = await StartWorkerAsync();
        using var logs = new LogRecorder();
        logs.Listen(api.Services);
        logs.Listen(worker.Services);
        var client = new OrganizationClient(admin, organization);
        var email = $"new@{organization.Slug}.test";
        var link = await CreateLinkAsync(client, organization.FacilityId);
        using var guest = api.CreateBrowser();

        var preview = await SendAsync(guest, "preview", new { code = link.Code });
        var early = await RequestAsync(guest, link.Code, "New Person", Password);
        var asked = await SendAsync(guest, "account", new { code = link.Code, email });
        var before = await ListAsync(client);
        var proof = await ReadCodeAsync(email, 1);
        var known = await SendAsync(guest, "preview", new { code = proof });
        var weak = await RequestAsync(guest, proof, "New Person", "short");
        var filed = await RequestAsync(guest, proof, "New Person", Password);
        var again = await RequestAsync(guest, proof, "New Person", Password);
        using var tooEarly = await guest.SignInAsync(organization.Slug, email, Password);
        var request = Assert.Single(await ListAsync(client));
        var approved = await DecideAsync(client, request, "approve");
        await mail.WaitAsync(email, 2);
        using var signIn = await guest.SignInAsync(organization.Slug, email, Password);

        Assert.Equal(["facility", "hasAccount", "offersPhone", "organization"],
            preview.Body.EnumerateObject().Select(field => field.Name).Order());
        Assert.Equal(JsonValueKind.Null, preview.Body.GetProperty("hasAccount").ValueKind);
        Assert.Equal((HttpStatusCode.Conflict, "join.address_required"), Refusal(early));
        Assert.Equal(Done, Refusal(asked));
        Assert.Empty(before);
        Assert.True(known.Status == HttpStatusCode.OK, $"{known.Status} {known.Body}");
        Assert.False(known.Body.GetProperty("hasAccount").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, weak.Status);
        Assert.Equal([Done, Invalid], [Refusal(filed), Refusal(again)]);
        Assert.Equal(HttpStatusCode.Unauthorized, tooEarly.StatusCode);
        Assert.Equal((email, "New Person", "Requester", "Pending"), (
            Text(request, "email"), Text(request, "displayName"), Text(request, "role"), Text(request, "status")));
        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);
        var member = Assert.Single((await client.ReadAsync("members?search=new@")).GetProperty("items").EnumerateArray());
        var grant = Assert.Single(member.GetProperty("grants").EnumerateArray());
        Assert.Equal("Requester", Text(grant, "role"));
        Assert.Equal(organization.FacilityId, grant.GetProperty("facilityId").GetGuid());
        foreach (var secret in new[] { link.Code, proof })
        {
            Assert.DoesNotContain(logs.Lines, line => line.Contains(secret, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(0L, await organization.ExecuteAsync(
                "SELECT (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND position($2 in payload::text) > 0) "
                + "+ (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND position($2 in details::text) > 0)",
                organization.Id, secret));
        }
    }

    [Fact]
    public async Task RevokedExpiredFullAndUnknownLinksLookTheSame()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var visitor = await api.SignInAsync(other);
        var client = new OrganizationClient(admin, organization);
        var site = await client.AddFacilityAsync("CLOSED");
        var revoked = await CreateLinkAsync(client, organization.FacilityId);
        var full = await CreateLinkAsync(client, organization.FacilityId, maxUses: 1);
        var closed = await CreateLinkAsync(client, site);
        await client.PostAsync($"join-links/{revoked.Id}/revoke", new { version = 1 });
        await client.PostAsync($"locations/{site}/deactivate", new { version = 1 });
        var last = await RequestAsync(visitor, full.Code);

        var codes = new List<string> { revoked.Code, full.Code, closed.Code, new('A', 64), string.Empty };
        var refusals = new List<(HttpStatusCode, string?)>();
        foreach (var code in codes)
        {
            refusals.AddRange(await TryAllAsync(visitor, code));
        }

        // The link is valid for one day, the session of the visitor only for some hours.
        var expired = await CreateLinkAsync(client, organization.FacilityId, validDays: 1);
        api.Clock.Advance(TimeSpan.FromDays(1));
        using var guest = api.CreateBrowser();
        refusals.AddRange(await TryAllAsync(guest, expired.Code));

        Assert.Equal(Done, Refusal(last));
        Assert.All(refusals, refusal => Assert.Equal(Invalid, refusal));
    }

    [Fact]
    public async Task APersonHasOneOpenRequestInAnOrganization()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var visitor = await api.SignInAsync(other);
        var client = new OrganizationClient(admin, organization);
        var link = await CreateLinkAsync(client, organization.FacilityId, Role.Technician);

        var filed = await Task.WhenAll(RequestAsync(visitor, link.Code), RequestAsync(visitor, link.Code));
        var member = await RequestAsync(admin, link.Code);
        using var access = await visitor.GetAsync($"/api/v1/orgs/{organization.Id}/members");
        var request = Assert.Single(await ListAsync(client));
        var rejected = await DecideAsync(client, request, "reject");
        var late = await client.PostAsync(
            $"join-requests/{Id(request)}/approve", new { version = rejected.Version });
        var members = await client.ReadAsync($"members?search={other.AdminEmail}");
        var retry = await RequestAsync(visitor, link.Code);
        var links = (await client.ReadAsync("join-links")).GetProperty("items").EnumerateArray().ToList();

        Assert.Equal([Done, (HttpStatusCode.Conflict, "join.pending")], filed.Select(Refusal).Order());
        Assert.Equal((HttpStatusCode.Conflict, "join.already_member"), Refusal(member));
        Assert.Equal(HttpStatusCode.NotFound, access.StatusCode);
        Assert.Equal("Rejected", Text(rejected.Body, "status"));
        Assert.Equal((HttpStatusCode.Conflict, "join.closed"), late.Refusal);
        Assert.Empty(members.GetProperty("items").EnumerateArray());
        Assert.Equal(Done, Refusal(retry));
        Assert.Equal(2, Assert.Single(links).GetProperty("uses").GetInt32());
    }

    [Fact]
    public async Task ParallelApprovalsCreateOneMembership()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var visitor = await api.SignInAsync(other);
        var client = new OrganizationClient(admin, organization);
        var link = await CreateLinkAsync(client, organization.FacilityId, Role.Technician);
        await RequestAsync(visitor, link.Code);
        var request = Assert.Single(await ListAsync(client));

        var answers = await Task.WhenAll(
            DecideAsync(client, request, "approve"), DecideAsync(client, request, "approve"));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.memberships m JOIN identity.users u ON u.id = m.user_id "
            + "WHERE m.tenant_id = $1 AND u.email = $2", organization.Id, other.AdminEmail));
    }

    [Fact]
    public async Task AnExistingAccountKeepsItsPassword()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var worker = await StartWorkerAsync();
        var client = new OrganizationClient(admin, organization);
        var email = $"former@{other.Slug}.test";
        await other.AddMemberAsync(email, Role.Planner);
        await other.DeactivateMemberAsync(email);
        var link = await CreateLinkAsync(client, organization.FacilityId);
        using var guest = api.CreateBrowser();

        await SendAsync(guest, "account", new { code = link.Code, email });
        var proof = await ReadCodeAsync(email, 1);
        var preview = await SendAsync(guest, "preview", new { code = proof });
        var filed = await RequestAsync(guest, proof, "Somebody Else", Password);
        var request = Assert.Single(await ListAsync(client));
        await DecideAsync(client, request, "approve");
        using var changed = await guest.SignInAsync(organization.Slug, email, Password);
        using var kept = await guest.SignInAsync(organization.Slug, email, TestOrganization.Password);

        Assert.True(preview.Body.GetProperty("hasAccount").GetBoolean());
        Assert.Equal(Done, Refusal(filed));
        Assert.Equal(email, Text(request, "displayName"));
        Assert.Equal(HttpStatusCode.Unauthorized, changed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, kept.StatusCode);
    }

    [Fact]
    public async Task OneAddressGetsOneMailInFiveMinutes()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);
        using var worker = await StartWorkerAsync();
        var client = new OrganizationClient(admin, organization);
        var email = $"often@{organization.Slug}.test";
        var link = await CreateLinkAsync(client, organization.FacilityId);
        using var guest = api.CreateBrowser();

        var first = await SendAsync(guest, "account", new { code = link.Code, email });
        var replaced = await ReadCodeAsync(email, 1);
        var second = await SendAsync(guest, "account", new { code = link.Code, email = email.ToUpperInvariant() });
        // The clock of the worker stands still, so the row gets older instead.
        await organization.ExecuteAsync(
            "UPDATE identity.join_proofs SET created_at = created_at - interval '5 minutes' WHERE tenant_id = $1",
            organization.Id);
        await SendAsync(guest, "account", new { code = link.Code, email });
        var current = await ReadCodeAsync(email, 2);
        var old = await SendAsync(guest, "preview", new { code = replaced });
        var wrong = await SendAsync(guest, "account", new { code = link.Code, email = "no address" });
        api.Clock.Advance(TimeSpan.FromDays(1));
        var expired = await SendAsync(guest, "preview", new { code = current });

        Assert.Equal([Done, Done], [Refusal(first), Refusal(second)]);
        Assert.Equal(2, (await mail.ReadAsync(email)).Count);
        Assert.Equal([Invalid, Invalid], [Refusal(old), Refusal(expired)]);
        Assert.Equal(["email"], wrong.Fields);
    }

    [Fact]
    public async Task ASiteAdministratorDecidesForTheOwnSiteOnly()
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        var manager = $"manager@{organization.Slug}.test";
        await organization.AddMemberAsync(manager, Role.FacilityAdmin);
        using var admin = await api.SignInAsync(organization);
        using var visitor = await api.SignInAsync(other);
        var whole = new OrganizationClient(admin, organization);
        var elsewhere = await whole.AddFacilityAsync("WEST");
        var hidden = await CreateLinkAsync(whole, elsewhere);
        await RequestAsync(visitor, hidden.Code);
        var request = Assert.Single(await ListAsync(whole));
        using var browser = await api.SignInAsync(organization, manager);
        var client = new OrganizationClient(browser, organization);

        var foreign = await PostLinkAsync(client, elsewhere, Role.Requester);
        var own = await PostLinkAsync(client, organization.FacilityId, Role.Technician);
        var revoke = await client.PostAsync($"join-links/{hidden.Id}/revoke", new { version = 1 });
        var approve = await DecideAsync(client, request, "approve");

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), foreign.Refusal);
        Assert.Equal(HttpStatusCode.Created, own.Status);
        Assert.Equal((HttpStatusCode.NotFound, "join.not_found"), revoke.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "join.not_found"), approve.Refusal);
        Assert.Empty(await ListAsync(client));
        Assert.Single((await client.ReadAsync("join-links")).GetProperty("items").EnumerateArray());
    }

    [Theory]
    [InlineData(Role.Planner, 7, 10, "role")]
    [InlineData(Role.OrgAdmin, 7, 10, "role")]
    [InlineData(Role.Requester, 0, 10, "validDays")]
    [InlineData(Role.Requester, 91, 10, "validDays")]
    [InlineData(Role.Requester, 7, 0, "maxUses")]
    [InlineData(Role.Requester, 7, 1001, "maxUses")]
    public async Task ALinkIsLimited(Role role, int validDays, int maxUses, string field)
    {
        await using var api = new ApiHost(database, keys);
        var organization = await TestOrganization.CreateAsync(database);
        using var admin = await api.SignInAsync(organization);

        var refused = await PostLinkAsync(
            new OrganizationClient(admin, organization), organization.FacilityId, role, validDays, maxUses);

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal([field], refused.Fields);
    }

    public void Dispose() => Directory.Delete(keys, recursive: true);

    private static string? Text(JsonElement item, string name) => item.GetProperty(name).GetString();

    private static Guid Id(JsonElement item) => item.GetProperty("id").GetGuid();

    private static (HttpStatusCode, string?) Refusal(Answer answer) =>
        answer.Status == HttpStatusCode.NoContent ? Done : answer.Refusal;

    private static Task<Answer> SendAsync(BrowserClient browser, string action, object body) =>
        OrganizationClient.AnswerAsync(browser.PostAsync($"/api/v1/join/{action}", body));

    private static Task<Answer> RequestAsync(
        BrowserClient browser, string code, string? displayName = null, string? password = null) =>
        SendAsync(browser, "request", new { code, displayName, password });

    private static async Task<IReadOnlyList<(HttpStatusCode, string?)>> TryAllAsync(BrowserClient browser, string code) =>
    [
        Refusal(await SendAsync(browser, "preview", new { code })),
        Refusal(await SendAsync(browser, "account", new { code, email = "somebody@example.test" })),
        Refusal(await RequestAsync(browser, code)),
    ];

    private static Task<Answer> PostLinkAsync(
        OrganizationClient client, Guid facilityId, Role role, int validDays = 7, int maxUses = 10) =>
        client.PostAsync("join-links", new { facilityId, role = role.ToString(), validDays, maxUses });

    private static async Task<(Guid Id, string Code)> CreateLinkAsync(
        OrganizationClient client, Guid facilityId, Role role = Role.Requester, int validDays = 7, int maxUses = 10)
    {
        var created = await PostLinkAsync(client, facilityId, role, validDays, maxUses);
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.StartsWith("<svg", Text(created.Body, "qrCode"), StringComparison.Ordinal);
        return (Id(created.Body.GetProperty("link")), Text(created.Body, "address")!.Split("/join#code=")[1]);
    }

    private static async Task<List<JsonElement>> ListAsync(OrganizationClient client) =>
        [.. (await client.ReadAsync("join-requests")).GetProperty("items").EnumerateArray()];

    private static Task<Answer> DecideAsync(OrganizationClient client, JsonElement request, string decision) =>
        client.PostAsync(
            $"join-requests/{Id(request)}/{decision}", new { version = request.GetProperty("version").GetInt32() });

    private async Task<string> ReadCodeAsync(string email, int count)
    {
        var code = (await mail.WaitAsync(email, count))[0].ReadLink("/join/request")["code"];
        await database.WaitForCodeAsync("identity.join_proofs", code);
        return code;
    }

    private async Task<IHost> StartWorkerAsync()
    {
        var settings = database.WorkerSettings.Concat(mail.Settings).Append(new("DataProtection:KeysPath", keys));
        var worker = WorkerHost.Build([.. settings.Select(setting => $"--{setting.Key}={setting.Value}")]);
        await worker.StartAsync(Token);
        return worker;
    }
}
