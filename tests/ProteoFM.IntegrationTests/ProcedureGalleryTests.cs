using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.IntegrationTests;

public sealed class ProcedureGalleryTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Gallery = "procedure-gallery";
    private const string Procedures = "procedures";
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
            .ToLookup(field => field.GetProperty("label").GetString()!, field => field.GetProperty("id").GetGuid());
        var question = Assert.Single(fields["Does the light come on when the mains power is off?"]);
        var defect = Assert.Single(fields["What is not in order?"]);
        var before = await StateAsync();

        var right = await PreviewAsync(question, value: true);
        var wrong = await PreviewAsync(question, value: false);

        Assert.False(StateOf(right, defect).GetProperty("isVisible").GetBoolean());
        Assert.True(StateOf(wrong, defect).GetProperty("isVisible").GetBoolean());
        Assert.Equal("Missing", StateOf(wrong, defect).GetProperty("fault").GetString());
        Assert.Equal(before, await StateAsync());
    }

    [Fact]
    public async Task ACopyIsADraftOfTheOrganizationInTheChosenLanguage()
    {
        var form = await admin.ReadAsync($"{Gallery}/{Lift}?language=de");

        var copied = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy(" L-1 ", language: "de"));

        var read = await admin.ReadAsync($"{Procedures}/{copied.Id}");
        var draft = await admin.ReadAsync($"{Procedures}/{copied.Id}/draft");
        Assert.Equal(HttpStatusCode.Created, copied.Status);
        Assert.Equal("L-1", read.GetProperty("code").GetString());
        Assert.Equal("Sichtkontrolle Aufzug", read.GetProperty("title").GetString());
        Assert.Equal(
            form.GetProperty("form").GetProperty("description").GetString(), read.GetProperty("description").GetString());
        Assert.Equal("Housing", read.GetProperty("sector").GetString());
        Assert.Equal("Mehrfamilienhaus", read.GetProperty("subSector").GetString());
        Assert.Equal("inspection", read.GetProperty("workType").GetProperty("key").GetString());
        Assert.Equal(JsonValueKind.Null, read.GetProperty("assetCategory").ValueKind);
        Assert.Equal(JsonValueKind.Null, read.GetProperty("publishedNumber").ValueKind);
        Assert.Equal((Lift, 1), OriginOf(read));
        Assert.True(JsonElement.DeepEquals(form.GetProperty("definition"), draft.GetProperty("definition")));
        Assert.Empty(draft.GetProperty("faults").EnumerateArray());
        Assert.Equal(
            HttpStatusCode.OK, (await admin.PostAsync($"{Procedures}/{copied.Id}/publish", new { version = 1 })).Status);
    }

    [Fact]
    public async Task ACopyCanHaveATitleOfItsOwnAndTheLanguageOfThePerson()
    {
        var own = (await admin.ReadAsync($"{Gallery}/{Lift}")).GetProperty("form").GetProperty("subSector")
            .GetProperty("name").GetString();

        var copied = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1", title: " Our lift "));

        Assert.Equal("Our lift", copied.Body.GetProperty("title").GetString());
        Assert.Equal(own, copied.Body.GetProperty("subSector").GetString());
    }

    [Fact]
    public async Task AKindOfWorkThatIsNotInUseIsLeftOut()
    {
        await organization.ExecuteAsync(
            "UPDATE org.work_types SET is_active = false WHERE tenant_id = $1 AND key = 'inspection'", organization.Id);

        var copied = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1"));

        Assert.Equal(HttpStatusCode.Created, copied.Status);
        Assert.Equal(JsonValueKind.Null, copied.Body.GetProperty("workType").ValueKind);
    }

    [Fact]
    public async Task ACopyThatIsNotRightIsRefusedAndLeavesNothing()
    {
        Assert.Equal(
            HttpStatusCode.Created, (await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1"))).Status);
        var before = await StateAsync();

        var taken = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1"));
        var outdated = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-2", version: 2));
        var unknown = await admin.PostAsync($"{Gallery}/unknown/copy", Copy("L-2"));
        var wrong = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy(" ", title: new string('x', 201)));
        var language = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-2", language: "xx"));
        var noVersion = await admin.PostAsync($"{Gallery}/{Lift}/copy", new { code = "L-2" });

        Assert.Equal((HttpStatusCode.Conflict, "procedure.code_taken"), taken.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), outdated.Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), unknown.Refusal);
        Assert.Equal(["code", "title"], wrong.Fields.Order(StringComparer.Ordinal));
        Assert.Equal(["language"], language.Fields);
        Assert.Equal(HttpStatusCode.BadRequest, noVersion.Status);
        Assert.Equal(before, await StateAsync());
    }

    [Fact]
    public async Task ARepeatedRequestMakesOneCopy()
    {
        var key = Guid.NewGuid().ToString();

        var first = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1"), key);
        var before = await StateAsync();
        var again = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1"), key);
        var other = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-2"), key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), again.Refusal);
        Assert.Equal("idempotency.mismatch", other.Refusal.Code);
        Assert.Equal(before, await StateAsync());
    }

    /// <summary>The library copies fields and marks, so only a direct copy names the ready form.</summary>
    [Fact]
    public async Task OnlyADirectCopyNamesTheReadyForm()
    {
        var copied = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1"));

        var again = await admin.PostAsync($"{Procedures}/{copied.Id}/copy", new { code = "L-2", title = "Lift" });
        var own = await admin.PostAsync(Procedures, new { code = "L-3", title = "Lift" });
        var changed = await admin.PutAsync(
            $"{Procedures}/{copied.Id}", new { version = 1, code = "L-4", title = "Changed" });

        Assert.Equal(JsonValueKind.Null, again.Body.GetProperty("origin").ValueKind);
        Assert.Equal(JsonValueKind.Null, own.Body.GetProperty("origin").ValueKind);
        Assert.Equal((Lift, 1), OriginOf(changed.Body));
    }

    /// <summary>A05-T: a second instance on the same database is the next version of the application.</summary>
    [Fact]
    public async Task ALaterVersionOfAReadyFormChangesNoCopy()
    {
        var copied = await admin.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1", language: "en"));
        var published = await admin.PostAsync($"{Procedures}/{copied.Id}/publish", new { version = 1 });
        Assert.Equal(HttpStatusCode.OK, published.Status);
        string[] paths = ["", "/draft", "/versions/1"];
        var before = await TextsAsync(admin, copied.Id, paths);
        var shipped = ProcedureGallery.Load();
        var changed = shipped.Get(Lift) with { Version = 2, Texts = shipped.Get("generator-test-run").Texts };

        await using var next = new ApiHost(database, keys) { Gallery = new ProcedureGallery([changed]) };
        var later = new OrganizationClient(await next.SignInAsync(organization), organization);
        var form = await later.ReadAsync($"{Gallery}/{Lift}?language=en");
        var after = await TextsAsync(later, copied.Id, paths);
        var outdated = await later.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-2"));
        var renewed = await later.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-2", version: 2, language: "en"));

        Assert.Equal("Generator test run", form.GetProperty("form").GetProperty("title").GetString());
        Assert.Equal(before, after);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), outdated.Refusal);
        Assert.Equal((Lift, 2), OriginOf(renewed.Body));
        Assert.Equal("Generator test run", renewed.Body.GetProperty("title").GetString());
        Assert.Equal(before, await TextsAsync(later, copied.Id, paths));
    }

    /// <summary>A15-T, first half.</summary>
    [Fact]
    public async Task TwoFormsWithTheSameTitleCanBeToldApart()
    {
        var items = (await admin.ReadAsync($"{Gallery}?search=pump%20service&language=en")).GetProperty("items")
            .EnumerateArray().ToList();

        var heating = await admin.PostAsync($"{Gallery}/heating-pump-service/copy", Copy("P-1", language: "en"));
        var waste = await admin.PostAsync($"{Gallery}/waste-water-pump-service/copy", Copy("P-2", language: "en"));

        Assert.Equal(["Pump service", "Pump service"], items.Select(item => item.GetProperty("title").GetString()));
        Assert.Equal(2, items.Select(item => item.GetProperty("code").GetString()).Distinct().Count());
        Assert.Equal(2, items.Select(item => item.GetProperty("description").GetString()).Distinct().Count());
        Assert.Equal(
            ["Apartment building", "Waste water plant"],
            items.Select(item => item.GetProperty("subSector").GetProperty("name").GetString()));
        Assert.Equal(heating.Body.GetProperty("title").GetString(), waste.Body.GetProperty("title").GetString());
        Assert.Equal(("heating-pump-service", 1), OriginOf(heating.Body));
        Assert.Equal(("waste-water-pump-service", 1), OriginOf(waste.Body));
        Assert.Equal("Apartment building", heating.Body.GetProperty("subSector").GetString());
        Assert.Equal("Waste water plant", waste.Body.GetProperty("subSector").GetString());
    }

    /// <summary>A15-T, second half. Whatever else a client sends along is ignored.</summary>
    [Fact]
    public async Task ACopyCarriesOnlyTheForm()
    {
        var person = await admin.AddMemberAsync("signer", Role.Technician);
        var user = await organization.ExecuteAsync("SELECT user_id FROM identity.memberships WHERE id = $1", person);
        var file = Guid.NewGuid();

        var copied = await admin.PostAsync($"{Gallery}/{Lift}/copy", new
        {
            code = "L-1",
            version = 1,
            language = "en",
            signature = file,
            files = new[] { file },
            assigneeId = person,
            answers = new[] { new { type = "file", fieldId = file, fileId = file, contentType = "image/png", bytes = 1 } },
        });

        Assert.Equal(HttpStatusCode.Created, copied.Status);
        var form = await admin.ReadAsync($"{Gallery}/{Lift}?language=en");
        var draft = await admin.ReadAsync($"{Procedures}/{copied.Id}/draft");
        Assert.True(JsonElement.DeepEquals(form.GetProperty("definition"), draft.GetProperty("definition")));
        var row = (string)(await organization.ExecuteAsync(
            "SELECT p::text FROM org.procedures p WHERE id = $1", copied.Id))!;
        Assert.All(
            [$"{person}", $"{user}", $"{file}", organization.AdminEmail, "signer"],
            trace => Assert.DoesNotContain(trace, row, StringComparison.Ordinal));
        Assert.Equal("0/0/0", await organization.ExecuteAsync(
            """
            SELECT concat((SELECT count(*) FROM org.files WHERE tenant_id = $1), '/',
                (SELECT count(*) FROM org.procedure_versions WHERE tenant_id = $1), '/',
                (SELECT count(*) FROM org.work_orders WHERE tenant_id = $1))
            """,
            organization.Id));
    }

    [Theory]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task OnlyWhoeverWritesTheLibraryCopies(Role role)
    {
        var person = await SignInAsync("person", role);
        var before = await StateAsync();

        Answer[] answers =
        [
            await person.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1")),
            await person.PostAsync($"{Gallery}/unknown/copy", Copy("L-1")),
            await person.PostAsync($"{Gallery}/{Lift}/copy", Copy("L-1", version: 2)),
        ];

        Assert.All(answers, answer => Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), answer.Refusal));
        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData(Role.Planner, HttpStatusCode.OK)]
    [InlineData(Role.Technician, HttpStatusCode.Forbidden)]
    [InlineData(Role.Requester, HttpStatusCode.Forbidden)]
    public async Task WhoeverReadsTheLibraryReadsTheGallery(Role role, HttpStatusCode expected)
    {
        var person = await SignInAsync("person", role);

        var library = await person.GetAsync(Procedures);
        var list = await person.GetAsync(Gallery);
        var form = await person.GetAsync($"{Gallery}/{Lift}");
        var preview = await person.PostAsync($"{Gallery}/{Lift}/preview", new { answers = Array.Empty<object>() });

        Assert.All([library, list, form, preview], answer => Assert.Equal(expected, answer.Status));
    }

    /// <summary>
    /// A person without the right does not learn whether a form exists, or whether the answers of a preview could be read. The
    /// body of a copy is different: the framework reads it before the right is checked, as for every other procedure.
    /// </summary>
    [Fact]
    public async Task TheRightIsCheckedBeforeTheFormAndTheAnswersOfAPreview()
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

    private static object Copy(string code, int version = 1, string? title = null, string? language = null) =>
        new { code, version, title, language };

    private static (string? Code, int Version) OriginOf(JsonElement procedure)
    {
        var origin = procedure.GetProperty("origin");
        return (origin.GetProperty("code").GetString(), origin.GetProperty("version").GetInt32());
    }

    private static IEnumerable<string?> Codes(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("code").GetString());

    private static JsonElement StateOf(Answer preview, Guid field) =>
        preview.Body.GetProperty("fields").EnumerateArray().Single(row => row.GetProperty("fieldId").GetGuid() == field);

    /// <summary>What the library says about a procedure, word for word.</summary>
    private static async Task<List<string>> TextsAsync(OrganizationClient client, Guid id, string[] paths)
    {
        var texts = new List<string>();
        foreach (var path in paths)
        {
            texts.Add((await client.ReadAsync($"{Procedures}/{id}{path}")).GetRawText());
        }

        return texts;
    }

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
