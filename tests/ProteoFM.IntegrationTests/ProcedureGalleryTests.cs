using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.IntegrationTests;

public sealed class ProcedureGalleryTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Gallery = "procedure-gallery";
    private const string Lift = "lift-visual-check";

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private OrganizationClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new OrganizationClient(await api.SignInAsync(organization), organization);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task TheListIsNarrowedByEveryMark()
    {
        var all = await admin.ReadAsync($"{Gallery}?language=en&pageSize=100");
        var pumps = await admin.ReadAsync($"{Gallery}?equipmentKind=pump&workKind=preventive&language=en");
        var pump = await admin.ReadAsync($"{Gallery}?equipmentKind=pump&sector=Housing&language=en");
        var store = await admin.ReadAsync($"{Gallery}?subSector=food_store&language=en");
        var found = await admin.ReadAsync($"{Gallery}?search=forklift&language=en");
        var second = await admin.ReadAsync($"{Gallery}?language=en&page=2&pageSize=5");

        Assert.Equal(ProcedureGallery.Load().Forms.Count, all.GetProperty("total").GetInt32());
        Assert.Equal(["heating-pump-service", "waste-water-pump-service"], Codes(pumps));
        Assert.Equal(["heating-pump-service"], Codes(pump));
        Assert.Equal(["cold-room-temperature"], Codes(store));
        Assert.Equal(["forklift-daily-check"], Codes(found));
        Assert.Equal(Codes(all).Skip(5).Take(5), Codes(second));
    }

    [Fact]
    public async Task ATitleBringsSuggestions()
    {
        var suggested = await admin.ReadAsync($"{Gallery}?suggestFor=Monthly%20generator%20run&language=en");
        var nothing = await admin.ReadAsync($"{Gallery}?suggestFor=Quarterly%20budget&language=en");

        Assert.Equal("generator-test-run", Codes(suggested).First());
        Assert.Empty(Codes(nothing));
    }

    [Theory]
    [InlineData("en", "Lift visual check", "Apartment building")]
    [InlineData("de", "Sichtkontrolle Aufzug", "Mehrfamilienhaus")]
    [InlineData("fr", "Contrôle visuel d’un ascenseur", "Immeuble d’habitation")]
    public async Task AFormComesInTheLanguageThatIsAskedFor(string language, string title, string subSector)
    {
        var read = await admin.ReadAsync($"{Gallery}/{Lift}?language={language}");

        Assert.Equal(language, read.GetProperty("language").GetString());
        Assert.Equal(title, read.GetProperty("form").GetProperty("title").GetString());
        Assert.Equal(subSector, read.GetProperty("form").GetProperty("subSector").GetProperty("name").GetString());
        Assert.NotEmpty(read.GetProperty("definition").GetProperty("sections").EnumerateArray());
    }

    [Fact]
    public async Task WhatDoesNotExistIsRefused()
    {
        var form = await admin.GetAsync($"{Gallery}/unknown");
        var preview = await admin.PostAsync($"{Gallery}/unknown/preview", new { answers = Array.Empty<object>() });
        var list = await admin.GetAsync($"{Gallery}?language=xx");
        var language = await admin.GetAsync($"{Gallery}/{Lift}?language=xx");
        var sector = await admin.GetAsync($"{Gallery}?sector=99");
        var title = await admin.GetAsync($"{Gallery}?suggestFor={new string('x', 201)}");

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), form.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), preview.Refusal);
        Assert.Equal(["language"], list.Fields);
        Assert.Equal(["language"], language.Fields);
        Assert.Equal(["sector"], sector.Fields);
        Assert.Equal(["suggestFor"], title.Fields);
    }

    [Fact]
    public async Task APreviewFollowsTheRulesAndStoresNothing()
    {
        var fields = (await admin.ReadAsync($"{Gallery}/emergency-light-test?language=en")).GetProperty("definition")
            .GetProperty("sections").EnumerateArray()
            .SelectMany(section => section.GetProperty("fields").EnumerateArray())
            .ToDictionary(field => field.GetProperty("label").GetString()!, field => field.GetProperty("id").GetGuid());
        var question = fields["Does the light come on when the mains power is off?"];
        var defect = fields["What is not in order?"];
        var before = await StateAsync();

        var right = await PreviewAsync(question, value: true);
        var wrong = await PreviewAsync(question, value: false);

        Assert.False(StateOf(right, defect).GetProperty("isVisible").GetBoolean());
        Assert.True(StateOf(wrong, defect).GetProperty("isVisible").GetBoolean());
        Assert.Equal("Missing", StateOf(wrong, defect).GetProperty("fault").GetString());
        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData(Role.Planner, HttpStatusCode.OK)]
    [InlineData(Role.Technician, HttpStatusCode.Forbidden)]
    [InlineData(Role.Requester, HttpStatusCode.Forbidden)]
    public async Task WhoeverReadsTheLibraryReadsTheGallery(Role role, HttpStatusCode expected)
    {
        var person = await SignInAsync("person", role);

        var library = await person.GetAsync("procedures");
        var list = await person.GetAsync(Gallery);
        var form = await person.GetAsync($"{Gallery}/{Lift}");
        var preview = await person.PostAsync($"{Gallery}/{Lift}/preview", new { answers = Array.Empty<object>() });

        Assert.All([library, list, form, preview], answer => Assert.Equal(expected, answer.Status));
    }

    /// <summary>A person without the right learns neither whether a form exists nor whether the body was right.</summary>
    [Fact]
    public async Task TheRightIsCheckedBeforeTheBodyAndTheForm()
    {
        var requester = await SignInAsync("requester", Role.Requester);

        Answer[] answers =
        [
            await requester.PostAsync($"{Gallery}/{Lift}/preview", new { nonsense = true }),
            await requester.GetAsync($"{Gallery}/unknown"),
            await requester.GetAsync($"{Gallery}?language=xx"),
        ];

        Assert.All(answers, answer => Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), answer.Refusal));
    }

    private static IEnumerable<string?> Codes(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("code").GetString());

    private static JsonElement StateOf(Answer preview, Guid field) =>
        preview.Body.GetProperty("fields").EnumerateArray().Single(row => row.GetProperty("fieldId").GetGuid() == field);

    private async Task<Answer> PreviewAsync(Guid fieldId, bool value)
    {
        var answer = await admin.PostAsync(
            $"{Gallery}/emergency-light-test/preview",
            new { answers = new object[] { new { type = "boolean", fieldId, value } } });
        Assert.Equal(HttpStatusCode.OK, answer.Status);
        return answer;
    }

    /// <summary>Everything that the gallery could leave behind, as one text.</summary>
    private Task<object?> StateAsync() => organization.ExecuteAsync(
        """
        SELECT concat((SELECT string_agg(p::text, ' ' ORDER BY id) FROM org.procedures p WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM org.procedure_versions WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM org.work_orders WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM org.files WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1))
        """,
        organization.Id);

    private async Task<OrganizationClient> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return new OrganizationClient(await api.SignInAsync(organization, email), organization);
    }
}
