using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Labels of locations, and what their page shows about the work there.</summary>
public sealed class LocationLabelTests(DatabaseFixture database) : WorkOrderTestBase(database)
{
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task TheCodeOfAnAreaDoesNotShowTheWorkOfItsNeighbor()
    {
        var (building, kitchen, office) = await CreateAreasAsync();
        var work = await CreateWorkAtAsync(kitchen, "Tap drips");
        using var browser = await Api.SignInAsync(Organization);

        var target = await ResolveAsync(browser, await LabelAsync(office));

        Assert.Equal(HttpStatusCode.OK, target.Status);
        Assert.Equal(("Location", office), (TextOf(target.Body, "kind"), target.Id));
        Assert.Empty(await WorkAtAsync(Admin, office));
        Assert.Equal([work], await WorkAtAsync(Admin, kitchen));

        // A place shows what is below it too.
        Assert.Equal([work], await WorkAtAsync(Admin, building));
        Assert.Equal([work], await WorkAtAsync(Admin, Organization.FacilityId));
        Assert.Empty(await WorkAtAsync(Admin, kitchen, isOpen: false));
    }

    [Fact]
    public async Task ALeakIsReportedWithoutAnAssetAndStandsInTheHistoryOfTheLocation()
    {
        var (_, kitchen, office) = await CreateAreasAsync();
        var code = await LabelAsync(kitchen);
        await Organization.AddMemberAsync(EmailOf("guest"), Role.Requester);
        using var browser = await Api.SignInAsync(Organization, EmailOf("guest"));
        var guest = new OrganizationClient(browser, Organization);
        var category = (await Admin.PostAsync("request-categories", new { name = "Water", priority = "High" })).Id;

        var scanned = await ResolveAsync(browser, code);
        var place = await guest.ReadAsync($"requests/locations/{scanned.Id}");
        var request = await guest.PostAsync("requests", new
        {
            facilityId = place.GetProperty("facilityId").GetGuid(),
            locationId = scanned.Id,
            categoryId = category,
            title = "Leak",
            description = "Water below the sink.",
        });

        Assert.Equal(["Main building", "Kitchen"], PathOf(place).Skip(1));
        Assert.Equal(HttpStatusCode.Created, request.Status);
        Assert.Equal(JsonValueKind.Null, request.Body.GetProperty("asset").ValueKind);
        Assert.Equal([request.Id], await WorkAtAsync(Admin, kitchen));
        Assert.Empty(await WorkAtAsync(Admin, office));

        var cancelled = await guest.PostAsync(
            $"requests/mine/{request.Id}/cancel", new { version = request.Version });
        Assert.Equal(HttpStatusCode.OK, cancelled.Status);
        Assert.Empty(await WorkAtAsync(Admin, kitchen));
        Assert.Equal([request.Id], await WorkAtAsync(Admin, kitchen, isOpen: false));
        Assert.Empty(await WorkAtAsync(Admin, office, isOpen: false));

        // Whoever asks for work gets the place for the form, and neither its page nor the work of others.
        Assert.Equal(Forbidden, (await guest.GetAsync($"locations/{kitchen}")).Refusal);
        Assert.Equal(Forbidden, (await guest.GetAsync($"locations/{kitchen}/work")).Refusal);
        Assert.Equal(Forbidden, (await guest.GetAsync($"locations/{kitchen}/history")).Refusal);
        Assert.Equal(Forbidden, (await guest.GetAsync($"locations/{kitchen}/files")).Refusal);
        Assert.Equal(Forbidden, (await guest.GetAsync($"locations/{kitchen}/labels/current")).Refusal);
    }

    [Fact]
    public async Task ARevokedLabelIsRefusedLikeAnUnknownOne()
    {
        var (_, kitchen, _) = await CreateAreasAsync();
        using var browser = await Api.SignInAsync(Organization);
        var first = await LabelAsync(kitchen);
        var second = await Admin.PostAsync($"locations/{kitchen}/labels", new { });
        var unknown = await ResolveAsync(browser, "2222222222");
        var replaced = await ResolveAsync(browser, first);

        Assert.Equal(NotFound, unknown.Refusal);
        Assert.Equal(NotFound, replaced.Refusal);
        Assert.Equal(WithoutTrace(unknown), WithoutTrace(replaced));
        Assert.Equal(kitchen, (await ResolveAsync(browser, CodeOf(second))).Id);

        var revoked = await Admin.PostAsync($"labels/{second.Id}/revoke", new { });
        var again = await Admin.PostAsync($"labels/{second.Id}/revoke", new { });

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (revoked.Status, again.Status));
        Assert.Equal(TextOf(revoked.Body, "revokedAt"), TextOf(again.Body, "revokedAt"));
        Assert.Equal(NotFound, (await ResolveAsync(browser, CodeOf(second))).Refusal);
        Assert.Equal(HttpStatusCode.NoContent, (await Admin.GetAsync($"locations/{kitchen}/labels/current")).Status);
        Assert.Equal(NotFound, (await Admin.GetAsync($"locations/{kitchen}/labels/current/svg")).Refusal);
        Assert.Equal(
            [
                "location.label_revoked", "location.label_created", "location.label_revoked", "location.label_created",
                "location.created",
            ],
            ItemsOf(await Admin.ReadAsync($"locations/{kitchen}/history")).Select(row => TextOf(row, "action")));
    }

    [Fact]
    public async Task AnInactiveLocationStillOpensButTakesNothingNew()
    {
        var (_, kitchen, _) = await CreateAreasAsync();
        var work = await CreateWorkAtAsync(kitchen, "Tap drips");
        var code = await LabelAsync(kitchen);
        await SignInAsync("guest", Role.Requester);
        using var browser = await Api.SignInAsync(Organization);
        using var guestBrowser = await Api.SignInAsync(Organization, EmailOf("guest"));
        var guest = new OrganizationClient(guestBrowser, Organization);
        var category = (await Admin.PostAsync("request-categories", new { name = "Water", priority = "High" })).Id;
        var before = await ResolveAsync(guestBrowser, code);
        var offered = await guest.GetAsync($"requests/locations/{kitchen}");
        var version = (await Admin.ReadAsync($"locations/{kitchen}")).GetProperty("version").GetInt32();
        var deactivated = await Admin.PostAsync($"locations/{kitchen}/deactivate", new { version });

        var seen = await ResolveAsync(browser, code);
        var seenByGuest = await ResolveAsync(guestBrowser, code);
        var renewed = await Admin.PostAsync($"locations/{kitchen}/labels", new { });
        var request = await guest.PostAsync("requests", new
        {
            facilityId = Organization.FacilityId,
            locationId = kitchen,
            categoryId = category,
            title = "Leak",
            description = "Water below the sink.",
        });

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (offered.Status, deactivated.Status));
        Assert.True(before.Body.GetProperty("isActive").GetBoolean());
        Assert.False(seen.Body.GetProperty("isActive").GetBoolean());
        Assert.False(seenByGuest.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal((kitchen, kitchen), (seen.Id, seenByGuest.Id));
        Assert.Equal((HttpStatusCode.Conflict, "label.location_inactive"), renewed.Refusal);
        Assert.Equal(NotFound, (await guest.GetAsync($"requests/locations/{kitchen}")).Refusal);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), request.Refusal);

        // The label is not replaced, and what happened there stays readable.
        Assert.Equal(code, CodeOf(await Admin.GetAsync($"locations/{kitchen}/labels/current")));
        Assert.Equal([work], await WorkAtAsync(Admin, kitchen));
        Assert.Equal(
            "location.deactivated", TextOf(ItemsOf(await Admin.ReadAsync($"locations/{kitchen}/history"))[0], "action"));
    }

    [Fact]
    public async Task ACodeGivesNoRightAndTellsNothing()
    {
        var west = await Admin.AddFacilityAsync("WEST");
        var valid = await Admin.PostAsync($"locations/{west}/labels", new { });
        var technician = await SignInAsync("tech", Role.Technician);
        await SignInAsync("site", Role.FacilityAdmin);
        await SignInAsync("guest", Role.Requester);
        var stranger = await TestOrganization.CreateAsync(Database);
        using var strangerBrowser = await Api.SignInAsync(stranger);
        using var nobody = Api.CreateBrowser();

        foreach (var name in new[] { "tech", "site", "guest" })
        {
            using var browser = await Api.SignInAsync(Organization, EmailOf(name));
            Assert.Equal(NotFound, (await ResolveAsync(browser, CodeOf(valid))).Refusal);
        }

        Assert.Equal(NotFound, (await ResolveAsync(strangerBrowser, CodeOf(valid))).Refusal);
        var refused = await ResolveAsync(nobody, CodeOf(valid));
        Assert.Equal(HttpStatusCode.Unauthorized, refused.Status);
        Assert.Equal(WithoutTrace(await ResolveAsync(nobody, "2222222222")), WithoutTrace(refused));
        Assert.DoesNotContain("WEST", refused.Body.GetRawText(), StringComparison.Ordinal);

        // A technician reads the label of the own site, and only a planner makes or revokes one.
        var own = await Admin.PostAsync($"locations/{Organization.FacilityId}/labels", new { });
        var read = await technician.Client.GetAsync($"locations/{Organization.FacilityId}/labels/current");
        Assert.Equal(CodeOf(own), CodeOf(read));
        Assert.Equal(
            Forbidden, (await technician.Client.PostAsync($"locations/{Organization.FacilityId}/labels", new { })).Refusal);
        Assert.Equal(Forbidden, (await technician.Client.PostAsync($"labels/{own.Id}/revoke", new { })).Refusal);
    }

    [Fact]
    public async Task ATechnicianSeesAtALocationOnlyTheOwnWorkAndNoDescription()
    {
        var (_, kitchen, _) = await CreateAreasAsync();
        var technician = await SignInAsync("tech", Role.Technician);
        var own = await CreateWorkAtAsync(kitchen, "Tap drips", technician.Member);
        var other = await CreateWorkAtAsync(kitchen, "Secret");

        var seen = await technician.Client.ReadAsync($"locations/{kitchen}/work");

        Assert.Equal(1, seen.GetProperty("total").GetInt32());
        Assert.Equal(own, Assert.Single(ItemsOf(seen)).GetProperty("id").GetGuid());
        Assert.DoesNotContain(ItemsOf(seen)[0].EnumerateObject(), field => field.Name == "description");
        Assert.Equal([other, own], await WorkAtAsync(Admin, kitchen));

        // The site of the work decides, and not that the person once did it.
        var west = await Admin.AddFacilityAsync("WEST");
        Assert.Equal(NotFound, (await technician.Client.GetAsync($"locations/{west}/work")).Refusal);
        Assert.Equal(NotFound, (await technician.Client.GetAsync($"locations/{west}/history")).Refusal);
        Assert.Equal(NotFound, (await technician.Client.GetAsync($"assets?locationId={west}")).Refusal);
    }

    [Fact]
    public async Task ALocationListsItsAssetsAndThoseBelow()
    {
        var (building, kitchen, office) = await CreateAreasAsync();
        var category = (await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" })).Id;
        var pump = (await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category,
            facilityId = Organization.FacilityId,
            locationId = kitchen,
            criticality = "Low",
        })).Id;

        Assert.Equal([pump], await AssetsAtAsync(kitchen));
        Assert.Equal([pump], await AssetsAtAsync(building));
        Assert.Equal([pump], await AssetsAtAsync(Organization.FacilityId));
        Assert.Empty(await AssetsAtAsync(office));
    }

    [Fact]
    public async Task TheCodesOfAssetsStillLeadToThem()
    {
        var category = (await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" })).Id;
        var asset = (await Admin.PostAsync("assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category,
            facilityId = Organization.FacilityId,
            criticality = "Low",
        })).Id;
        var code = CodeOf(await Admin.PostAsync($"assets/{asset}/labels", new { }));
        using var browser = await Api.SignInAsync(Organization);

        var target = await ResolveAsync(browser, code);
        await Admin.PostAsync($"assets/{asset}/labels", new { });

        Assert.Equal(("Asset", asset), (TextOf(target.Body, "kind"), target.Id));
        Assert.Equal((HttpStatusCode.Conflict, "label.revoked"), (await ResolveAsync(browser, code)).Refusal);

        // The older address knows assets only.
        var ofSite = await LabelAsync(Organization.FacilityId);
        Assert.Equal(
            NotFound, (await OrganizationClient.AnswerAsync(browser.GetAsync($"/api/v1/labels/{ofSite}"))).Refusal);
    }

    [Fact]
    public async Task ACodeNamesItsSiteToAPersonWithDifferentRightsInTwoSites()
    {
        var west = await Admin.AddFacilityAsync("WEST");
        var category = (await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" })).Id;
        var mixed = (await SignInAsync("mixed", Role.Technician)).Member;
        await SignInAsync("guest", Role.Requester);
        var granted = await Admin.PutAsync($"members/{mixed}/roles", new
        {
            version = 1,
            grants = new[]
            {
                new { role = "Technician", facilityId = Organization.FacilityId },
                new { role = "Requester", facilityId = west },
            },
        });
        Assert.True(granted.Status is HttpStatusCode.OK or HttpStatusCode.NoContent);

        // New rights end the session, so the person signs in after they were given.
        using var browser = await Api.SignInAsync(Organization, EmailOf("mixed"));
        using var guest = await Api.SignInAsync(Organization, EmailOf("guest"));
        foreach (var site in new[] { Organization.FacilityId, west })
        {
            var asset = (await Admin.PostAsync("assets", new
            {
                code = site == west ? "P-2" : "P-1",
                name = "Pump",
                categoryId = category,
                facilityId = site,
                criticality = "Low",
            })).Id;
            var ofAsset = CodeOf(await Admin.PostAsync($"assets/{asset}/labels", new { }));
            var ofSite = await LabelAsync(site);
            foreach (var code in new[] { ofAsset, ofSite })
            {
                Assert.Equal(site, (await ResolveAsync(browser, code)).Body.GetProperty("facilityId").GetGuid());

                // A person without any right there learns nothing, also not the id of the site.
                var other = await ResolveAsync(guest, code);
                Assert.Equal(site == west ? HttpStatusCode.NotFound : HttpStatusCode.OK, other.Status);
                Assert.Equal(site != west, other.Body.TryGetProperty("facilityId", out _));
            }
        }
    }

    [Fact]
    public async Task LabelsAtTheSameTimeLeaveOneValid()
    {
        var labels = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => Admin.PostAsync($"locations/{Organization.FacilityId}/labels", new { })));

        Assert.All(labels, label => Assert.Equal(HttpStatusCode.Created, label.Status));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.location_labels WHERE tenant_id = $1 AND revoked_at IS NULL", Organization.Id));
    }

    [Fact]
    public async Task ThePrintedLabelHoldsTheAddressAndTheCodeOfTheLocation()
    {
        var (_, kitchen, _) = await CreateAreasAsync();
        var code = await LabelAsync(kitchen);
        using var browser = await Api.SignInAsync(Organization);

        using var answer = await browser.GetAsync(
            $"/api/v1/orgs/{Organization.Id}/locations/{kitchen}/labels/current/svg");
        var image = XDocument.Parse(await answer.Content.ReadAsStringAsync(Token));

        Assert.Equal("attachment", answer.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Contains(
            image.Descendants(),
            node => node.Name.LocalName == "desc" && node.Value.EndsWith($"/q/{code}", StringComparison.Ordinal));
        Assert.Contains(image.Descendants(), node => node.Name.LocalName == "text" && node.Value == "K");
    }

    private static string CodeOf(Answer label) => TextOf(label.Body, "code")!;

    private static IEnumerable<string?> PathOf(JsonElement place) =>
        place.GetProperty("path").EnumerateArray().Select(name => name.GetString());

    /// <summary>What an answer tells, without the number that is different for each request.</summary>
    private static IEnumerable<string> WithoutTrace(Answer answer) => answer.Body.EnumerateObject()
        .Where(field => field.Name is not ("traceId" or "instance")).Select(field => $"{field.Name}: {field.Value}");

    private static Task<Answer> ResolveAsync(BrowserClient browser, string code) =>
        OrganizationClient.AnswerAsync(browser.GetAsync($"/api/v1/labels/{Uri.EscapeDataString(code)}/target"));

    private static async Task<IReadOnlyList<Guid>> WorkAtAsync(OrganizationClient person, Guid location, bool isOpen = true) =>
        IdsOf(await person.ReadAsync($"locations/{location}/work?open={(isOpen ? "true" : "false")}"));

    private static IReadOnlyList<Guid> IdsOf(JsonElement page) =>
        [.. ItemsOf(page).Select(row => row.GetProperty("id").GetGuid())];

    private async Task<IReadOnlyList<Guid>> AssetsAtAsync(Guid location) =>
        IdsOf(await Admin.ReadAsync($"assets?locationId={location}"));

    private async Task<string> LabelAsync(Guid location)
    {
        var label = await Admin.PostAsync($"locations/{location}/labels", new { });
        Assert.Equal(HttpStatusCode.Created, label.Status);
        return CodeOf(label);
    }

    private async Task<(Guid Building, Guid Kitchen, Guid Office)> CreateAreasAsync()
    {
        var building = await CreateLocationAsync(Organization.FacilityId, "Building", "B", "Main building");
        return (
            building, await CreateLocationAsync(building, "Area", "K", "Kitchen"),
            await CreateLocationAsync(building, "Area", "O", "Office"));
    }

    private async Task<Guid> CreateLocationAsync(Guid parentId, string kind, string code, string name)
    {
        var created = await Admin.PostAsync("locations", new { parentId, kind, code, name });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<Guid> CreateWorkAtAsync(Guid location, string title, Guid? assignee = null)
    {
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            locationId = location,
            workTypeId = WorkType,
            priority = "Medium",
            title,
            description = "Only for the people who do it.",
            assignment = new { assigneeId = assignee },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }
}
