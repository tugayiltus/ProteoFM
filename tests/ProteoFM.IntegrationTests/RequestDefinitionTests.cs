using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>How an administrator writes, checks, previews, publishes and archives a service of the catalog.</summary>
public sealed class RequestDefinitionTests(DatabaseFixture database) : CatalogTestBase(database)
{
    private static readonly string[] PhotoTypes = ["image/jpeg"];
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private static readonly (HttpStatusCode, string) Faulty = (HttpStatusCode.Conflict, "request_definition.faulty");

    [Fact]
    public async Task ADraftWithFaultsIsKeptButNotPublished()
    {
        var service = await AddDraftAsync("Terminal fault", FormOf());
        var empty = await Admin.ReadAsync($"request-definitions/{service}/draft");
        Assert.NotEmpty(empty.GetProperty("faults").EnumerateArray());
        Assert.Equal(Faulty, (await StepAsync(service, "publish")).Refusal);

        // The portal has no way to answer a field of a later phase.
        var late = Guid.NewGuid();
        await SaveDraftAsync(service, FormOf(
            TextField(Guid.NewGuid(), Label),
            new { type = "text", id = late, phase = "HandOver", label = "Late", isRequired = false }));
        var unsupported = (await Admin.ReadAsync($"request-definitions/{service}/draft")).GetProperty("unsupportedFieldIds");
        Assert.Equal(late, Assert.Single(unsupported.EnumerateArray()).GetGuid());
        Assert.Equal(Faulty, (await StepAsync(service, "publish")).Refusal);

        await SaveDraftAsync(service, Terminal().Definition);
        var published = await StepAsync(service, "publish");
        Assert.Equal(1, published.Body.GetProperty("publishedNumber").GetInt32());
    }

    [Fact]
    public async Task APublishedVersionNeverChanges()
    {
        var service = await AddServiceAsync("Terminal fault", Terminal().Definition);
        var address = $"request-definitions/{service}/versions";
        var before = (await Admin.ReadAsync($"{address}/1")).GetRawText();

        await SaveDraftAsync(service, Terminal("Serial number").Definition);
        Assert.Equal(before, (await Admin.ReadAsync($"{address}/1")).GetRawText());
        await StepAsync(service, "publish");
        await StepAsync(service, "archive");

        Assert.Equal(before, (await Admin.ReadAsync($"{address}/1")).GetRawText());
        Assert.Equal(NotFound, (await Admin.GetAsync($"{address}/3")).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "request_definition.archived"),
            (await SaveDraftAsync(service, Terminal().Definition)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(service, "activate")).Status);
        Assert.Equal(["Terminal fault"], TitlesOf(await CatalogAsync(Requester.Client)));
    }

    [Fact]
    public async Task ThePreviewAnswersForARoleInAFacility()
    {
        var elsewhere = await Admin.AddFacilityAsync("F2");
        var form = Terminal();
        var service = await AddDraftAsync("Terminal fault", form.Definition, facilities: [Organization.FacilityId]);

        var here = await PreviewAsync(service, Organization.FacilityId, form.Answers());
        Assert.True(here.GetProperty("isOffered").GetBoolean());
        Assert.False(IsVisible(here, form.Details));
        Assert.False((await PreviewAsync(service, elsewhere, [])).GetProperty("isOffered").GetBoolean());

        var other = await PreviewAsync(
            service, Organization.FacilityId, [new { fieldId = form.Fault, optionIds = new[] { form.Other } }]);
        Assert.True(IsVisible(other, form.Details));
        Assert.Empty(TitlesOf(await CatalogAsync(Requester.Client)));
        Assert.Empty(ItemsOf(await Requester.Client.ReadAsync("requests/mine")));
    }

    [Fact]
    public async Task OnlyTheFirstOfTwoSavesCounts()
    {
        var service = await AddDraftAsync("Terminal fault", Terminal().Definition);
        var version = await ServiceVersionAsync(service);

        var saved = await Task.WhenAll(Enumerable.Range(0, 2).Select(number => Admin.PutAsync(
            $"request-definitions/{service}/draft", new { version, definition = Terminal($"Number {number}").Definition })));
        Assert.Single(saved, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(VersionConflict, Assert.Single(saved, answer => answer.Status != HttpStatusCode.OK).Refusal);

        version = await ServiceVersionAsync(service);
        var published = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            Admin.PostAsync($"request-definitions/{service}/publish", new { version })));
        Assert.Single(published, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(VersionConflict, Assert.Single(published, answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.request_definition_versions WHERE definition_id = $1", service));
    }

    [Theory]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task OnlyTheOrganizationWritesTheCatalog(Role role)
    {
        var service = await AddServiceAsync("Terminal fault", Terminal().Definition);
        var person = (await SignInAsync("other", role)).Client;

        // The rights come first, so nobody without them makes the server read a form.
        var broken = new { version = 1, definition = "no form" };
        Answer[] refused =
        [
            await person.GetAsync("request-definitions"),
            await person.GetAsync($"request-definitions/{service}/draft"),
            await person.PutAsync($"request-definitions/{service}/draft", broken),
            await person.PostAsync($"request-definitions/{service}/draft/preview", broken),
            await person.PostAsync($"request-definitions/{service}/publish", new { version = 1 }),
            await person.PostAsync($"request-definitions/{service}/archive", new { version = 1 }),
            await person.GetAsync($"request-categories/{Category}/placement"),
        ];

        Assert.All(refused, answer => Assert.Equal(Forbidden, answer.Refusal));
    }

    [Fact]
    public async Task ATextWithAZeroCharacterIsRefused()
    {
        var service = await AddDraftAsync("Terminal fault", Terminal().Definition);
        var version = await ServiceVersionAsync(service);

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveDraftAsync(service, Terminal("Zero\0").Definition)).Status);
        var named = await Admin.PostAsync("request-definitions", new
        {
            categoryId = Category,
            title = "Zero\0",
            position = 0,
            facilityIds = Array.Empty<Guid>(),
            departmentIds = Array.Empty<Guid>(),
        });
        Assert.NotNull(CodeOf(named, "title"));
        Assert.Equal(version, await ServiceVersionAsync(service));
    }

    /// <summary>Every file field takes one photo, and a request takes ten of them.</summary>
    [Fact]
    public async Task AFormAsksForNoMorePhotosThanARequestTakes()
    {
        var service = await AddDraftAsync("Terminal fault", PhotoForm(11));
        Assert.Equal(
            (HttpStatusCode.Conflict, "request_definition.too_many_files"), (await StepAsync(service, "publish")).Refusal);

        Assert.Equal(HttpStatusCode.OK, (await SaveDraftAsync(service, PhotoForm(10))).Status);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(service, "publish")).Status);
    }

    [Fact]
    public async Task AFormThatRefersToAPersonAnAssetOrAFileIsNotPublished()
    {
        var service = await AddDraftAsync("Terminal fault", Terminal().Definition);
        foreach (var (field, fault) in new (object Field, string Fault)[]
        {
            (new { type = "text", id = Guid.NewGuid(), phase = "Start", label = "A", responsibleId = Requester.Member }, "UnknownPerson"),
            (new { type = "text", id = Guid.NewGuid(), phase = "Start", label = "A", assetId = Guid.NewGuid() }, "UnknownAsset"),
            (new { type = "text", id = Guid.NewGuid(), phase = "Start", label = "A", documentId = Guid.NewGuid() }, "FileNotStored"),
        })
        {
            Assert.Equal(HttpStatusCode.OK, (await SaveDraftAsync(service, FormOf(field))).Status);

            var draft = await Admin.ReadAsync($"request-definitions/{service}/draft");
            Assert.Equal(fault, TextOf(Assert.Single(draft.GetProperty("faults").EnumerateArray()), "kind"));
            Assert.Equal(Faulty, (await StepAsync(service, "publish")).Refusal);
        }
    }

    [Fact]
    public async Task AFormWithAnUnknownMemberIsRefused()
    {
        var service = await AddDraftAsync("Terminal fault", Terminal().Definition);
        var refused = await SaveDraftAsync(service, FormOf(
            new { type = "text", id = Guid.NewGuid(), phase = "Start", label = "A", isRequired = true, isHidden = true }));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
    }

    private static object PhotoForm(int fields) => FormOf([.. Enumerable.Range(1, fields).Select(number => new
    {
        type = "photo",
        id = Guid.NewGuid(),
        phase = "Start",
        label = $"Photo {number}",
        isRequired = false,
        contentTypes = PhotoTypes,
        largestBytes = 5_000_000,
    })]);

    private static bool IsVisible(JsonElement preview, Guid field) => preview.GetProperty("evaluation").GetProperty("fields")
        .EnumerateArray().Single(row => row.GetProperty("fieldId").GetGuid() == field).GetProperty("isVisible").GetBoolean();

    private async Task<JsonElement> PreviewAsync(Guid service, Guid facility, object[] answers)
    {
        var shown = await Admin.PostAsync(
            $"request-definitions/{service}/draft/preview", new { facilityId = facility, role = "Requester", answers });
        Assert.True(shown.Status == HttpStatusCode.OK, $"{shown.Status} {shown.Body}");
        return shown.Body;
    }
}
