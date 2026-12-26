using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The links that open a place to people without an account.</summary>
public sealed class GuestLinkTests(DatabaseFixture database) : GuestTestBase(database)
{
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task TheAddressIsShownOnceAndOnlyItsHashStays()
    {
        Assert.Empty(ItemsOf(await Admin.ReadAsync("guest-links")));
        var place = (await Admin.PostAsync("locations", new
        {
            parentId = Organization.FacilityId,
            kind = "Area",
            code = "HALL",
            name = "Entrance hall",
        })).Id;

        var created = await PostLinkAsync(Admin, [Service], place, days: 7, key: "one-link");
        var again = await PostLinkAsync(Admin, [Service], place, days: 7, key: "one-link");
        var code = TextOf(created.Body, "address")!.Split(CodeMark)[1];
        var listed = Assert.Single(ItemsOf(await Admin.ReadAsync("guest-links")));
        var seen = await PreviewAsync(code);

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.StartsWith("https://fm.example.test/guest/requests/new#", TextOf(created.Body, "address"), StringComparison.Ordinal);
        Assert.StartsWith("<svg", TextOf(created.Body, "qrCode"), StringComparison.Ordinal);
        Assert.Equal(64, code.Length);
        Assert.DoesNotContain(code, listed.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(("Active", 0), (TextOf(listed, "status"), listed.GetProperty("requests").GetInt32()));
        Assert.Equal("Report a fault", TextOf(Assert.Single(listed.GetProperty("services").EnumerateArray()), "name"));
        Assert.Equal("Entrance hall", listed.GetProperty("place").EnumerateArray().Last().GetString());
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.guest_links WHERE tenant_id = $1 AND code_hash = sha256(convert_to($2, 'UTF8'))",
            Organization.Id, code));
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND position($2 in details::text) > 0",
            Organization.Id, code));
        Assert.Equal(["organizationName", "place", "services"], NamesOf(seen.Body));
        Assert.Equal("Entrance hall", seen.Body.GetProperty("place").EnumerateArray().Last().GetString());
        var service = Assert.Single(seen.Body.GetProperty("services").EnumerateArray());
        Assert.Equal((ServiceVersion, "Report a fault"), (service.GetProperty("versionId").GetGuid(), TextOf(service, "title")));
    }

    [Fact]
    public async Task OnlyServicesThatAreOpenToEverybodyCanBeOffered()
    {
        var form = FormOf(TextField(Guid.NewGuid(), Label, isRequired: false));
        var personal = await AddCategoryAsync("Personal");
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(personal, await CreateTeamAsync())).Status);
        var site = await Admin.AddFacilityAsync("ANNEX");
        Guid[] closed =
        [
            await AddServiceAsync("Certificate", form, personal),
            await AddServiceAsync("For a department", form, departments: [await AddDepartmentAsync("LAB")]),
            await AddServiceAsync("For another site", form, facilities: [site]),
            await AddDraftAsync("Draft", form),
            Guid.NewGuid(),
        ];

        var offered = await Admin.GetAsync($"guest-links/services?facilityId={Organization.FacilityId}");
        var refused = new List<string?>();
        foreach (var service in closed)
        {
            refused.Add(CodeOf(await PostLinkAsync(Admin, [Service, service]), "definitionIds"));
        }

        Assert.Equal("Report a fault", TextOf(Assert.Single(offered.Body.EnumerateArray()), "name"));
        Assert.All(refused, code => Assert.Equal("not_supported", code));
        Assert.Equal("not_supported", CodeOf(await PostLinkAsync(Admin, []), "definitionIds"));
        Assert.Empty(ItemsOf(await Admin.ReadAsync("guest-links")));
    }

    /// <summary>The organization decides later that a category is sensitive. The links that are open follow at once.</summary>
    [Fact]
    public async Task AServiceThatBecomesSensitiveLeavesEveryLink()
    {
        var link = await OpenLinkAsync();
        Assert.Equal(HttpStatusCode.OK, (await MakeSensitiveAsync(Category, await CreateTeamAsync())).Status);

        var seen = await PreviewAsync(link.Code);
        var sent = await SendAsGuestAsync(link.Code);

        Assert.Empty(seen.Body.GetProperty("services").EnumerateArray());
        Assert.Equal(WrongTarget, sent.Refusal);
        Assert.Equal(0, await CountRequestsAsync());
    }

    [Theory]
    [InlineData(Role.Requester)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Planner)]
    public async Task WhoDoesNotManageThePlacesOpensNone(Role role)
    {
        var person = await SignInAsync("person", role);
        var link = await OpenLinkAsync();

        Assert.Equal(Forbidden, (await PostLinkAsync(person.Client, [Service])).Refusal);
        Assert.Equal(Forbidden, (await person.Client.GetAsync("guest-links")).Refusal);
        Assert.Equal(Forbidden, (await person.Client.PostAsync($"guest-links/{link.Id}/revoke", new { version = 1 })).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await PreviewAsync(link.Code)).Status);
    }

    [Fact]
    public async Task AnAdministratorOfOneSiteOpensOnlyPlacesThere()
    {
        var site = await Admin.AddFacilityAsync("ANNEX");
        var person = await SignInAsync("site", Role.FacilityAdmin);
        var link = await OpenLinkAsync(facility: site);

        var own = await PostLinkAsync(person.Client, [Service]);
        var foreign = await PostLinkAsync(person.Client, [Service], facility: site);

        Assert.Equal(HttpStatusCode.Created, own.Status);
        Assert.Equal(Forbidden, foreign.Refusal);
        Assert.Equal(Forbidden, (await person.Client.GetAsync($"guest-links/services?facilityId={site}")).Refusal);
        Assert.Equal(NotFound, (await person.Client.PostAsync($"guest-links/{link.Id}/revoke", new { version = 1 })).Refusal);
        Assert.Single(ItemsOf(await person.Client.ReadAsync("guest-links")));
        Assert.Equal(2, ItemsOf(await Admin.ReadAsync("guest-links")).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(367)]
    public async Task ATimedLinkIsLimited(int days) =>
        Assert.Equal("not_supported", CodeOf(await PostLinkAsync(Admin, [Service], days: days), "validDays"));

    [Fact]
    public async Task AClosedLinkOpensNoRequestAndLooksLikeAnUnknownOne()
    {
        var site = await Admin.AddFacilityAsync("CLOSED");
        var revoked = await OpenLinkAsync();
        var closed = await OpenLinkAsync(facility: site);
        var timed = await OpenLinkAsync(days: 1);
        var key = await SentAsync(revoked.Code);
        Assert.Equal(HttpStatusCode.OK, (await RevokeAsync(revoked)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await RevokeAsync(revoked)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync($"locations/{site}/deactivate", new { version = 1 })).Status);
        var refusals = new List<(HttpStatusCode, string?)>();
        foreach (var code in new[] { revoked.Code, closed.Code, new('A', 64), string.Empty })
        {
            refusals.AddRange(await TryAllAsync(code));
        }

        Api.Clock.Advance(TimeSpan.FromDays(1));
        refusals.AddRange(await TryAllAsync(timed.Code));

        Assert.All(refusals, refusal => Assert.Equal(InvalidLink, refusal));
        Assert.Equal(1, await CountRequestsAsync());
        Assert.Equal("Waiting", TextOf((await StatusAsync(key)).Body, "status"));
    }

    private async Task<IReadOnlyList<(HttpStatusCode, string?)>> TryAllAsync(string code) =>
    [
        (await PreviewAsync(code)).Refusal,
        (await AddPhotoAsync(code, NewSendKey())).Refusal,
        (await SendAsGuestAsync(code)).Refusal,
    ];
}
