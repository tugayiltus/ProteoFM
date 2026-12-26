using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.IntegrationTests;

public sealed class ProcedureTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Procedures = "procedures";
    private const string Question = "00000001-0000-0000-0000-000000000001";
    private const string Reason = "00000002-0000-0000-0000-000000000001";
    private const string Unknown = "00000009-0000-0000-0000-000000000001";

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
    public async Task ANewProcedureKeepsWhatItIsFoundBy()
    {
        var category = await CategoryAsync("PUMP");
        var type = await WorkTypeAsync();

        var created = await admin.PostAsync(Procedures, new
        {
            code = " P-1 ",
            title = " Check the pump ",
            description = " Every month. ",
            sector = "Healthcare",
            subSector = " Clinic ",
            assetCategoryId = category,
            workTypeId = type,
        });
        var read = await admin.ReadAsync($"{Procedures}/{created.Id}");
        var draft = await admin.ReadAsync($"{Procedures}/{created.Id}/draft");

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal("P-1", read.GetProperty("code").GetString());
        Assert.Equal("Check the pump", read.GetProperty("title").GetString());
        Assert.Equal("Every month.", read.GetProperty("description").GetString());
        Assert.Equal("Healthcare", read.GetProperty("sector").GetString());
        Assert.Equal("Clinic", read.GetProperty("subSector").GetString());
        Assert.Equal("PUMP", read.GetProperty("assetCategory").GetProperty("code").GetString());
        Assert.Equal("inspection", read.GetProperty("workType").GetProperty("key").GetString());
        Assert.True(read.GetProperty("isActive").GetBoolean());
        Assert.Equal(JsonValueKind.Null, read.GetProperty("publishedNumber").ValueKind);
        Assert.Empty(draft.GetProperty("definition").GetProperty("sections").EnumerateArray());
        Assert.Equal(["NoFields"], Faults(draft));
    }

    [Fact]
    public async Task ACodeIsUsedOnceButATitleCanBeUsedAgain()
    {
        var first = await admin.PostAsync(Procedures, New("P-1", "Check the pump"));
        var second = await admin.PostAsync(Procedures, New("P-2", "Check the pump"));

        var twice = await admin.PostAsync(Procedures, New("P-1", "Another"));
        var renamed = await admin.PutAsync($"{Procedures}/{second.Id}", Change(1, "P-1", "Check the pump"));
        var copied = await admin.PostAsync($"{Procedures}/{first.Id}/copy", new { code = "P-2", title = "Copy" });

        Assert.Equal(HttpStatusCode.Created, second.Status);
        Assert.All(
            [twice, renamed, copied],
            answer => Assert.Equal((HttpStatusCode.Conflict, "procedure.code_taken"), answer.Refusal));
    }

    [Fact]
    public async Task EveryMarkIsChecked()
    {
        var wrong = await admin.PostAsync(Procedures, new
        {
            code = " ",
            title = "",
            description = new string('x', 4001),
            subSector = new string('x', 201),
        });
        var category = await admin.PostAsync(Procedures, new { code = "P", title = "P", assetCategoryId = Guid.NewGuid() });
        var type = await admin.PostAsync(Procedures, new { code = "P", title = "P", workTypeId = Guid.NewGuid() });

        Assert.Equal(["code", "description", "subSector", "title"], wrong.Fields.Order(StringComparer.Ordinal));
        Assert.Equal(["assetCategoryId"], category.Fields);
        Assert.Equal(["workTypeId"], type.Fields);
    }

    [Fact]
    public async Task AMarkThatIsNotInUseCanStayButNotBeChosen()
    {
        var category = await CategoryAsync("OLD");
        var type = await WorkTypeAsync();
        var marked = (await admin.PostAsync(
            Procedures, new { code = "P-1", title = "Pump", assetCategoryId = category, workTypeId = type })).Id;
        var plain = (await admin.PostAsync(Procedures, New("P-2", "Pump"))).Id;
        await PublishAsync(marked);
        await StopUsingMarksAsync(category);

        var made = await admin.PostAsync(Procedures, new { code = "P-3", title = "Pump", assetCategoryId = category });
        var madeByType = await admin.PostAsync(Procedures, new { code = "P-3", title = "Pump", workTypeId = type });
        var chosen = await admin.PutAsync(
            $"{Procedures}/{plain}", new { version = 1, code = "P-2", title = "Pump", assetCategoryId = category });
        var chosenType = await admin.PutAsync(
            $"{Procedures}/{plain}", new { version = 1, code = "P-2", title = "Pump", workTypeId = type });
        var kept = await admin.PutAsync($"{Procedures}/{marked}", new
        {
            version = 3,
            code = "P-1",
            title = "Pump and motor",
            assetCategoryId = category,
            workTypeId = type,
        });
        var copies = new[]
        {
            await admin.PostAsync($"{Procedures}/{marked}/copy", new { code = "P-4", title = "Pump" }),
            await admin.PostAsync($"{Procedures}/{marked}/copy", new { code = "P-5", title = "Pump", number = 1 }),
        };

        Assert.Equal(["assetCategoryId"], made.Fields);
        Assert.Equal(["workTypeId"], madeByType.Fields);
        Assert.Equal(["assetCategoryId"], chosen.Fields);
        Assert.Equal(["workTypeId"], chosenType.Fields);
        Assert.Equal(HttpStatusCode.OK, kept.Status);
        Assert.All(copies, copy =>
        {
            Assert.Equal(HttpStatusCode.Created, copy.Status);
            Assert.Equal(JsonValueKind.Null, copy.Body.GetProperty("assetCategory").ValueKind);
            Assert.Equal(JsonValueKind.Null, copy.Body.GetProperty("workType").ValueKind);
        });
    }

    [Theory]
    [InlineData("search=a%00b", "search")]
    [InlineData("subSector=a%00b", "subSector")]
    [InlineData("sector=99", "sector")]
    public async Task AFilterThatCannotBeUsedIsRefused(string filter, string field)
    {
        var refused = await admin.GetAsync($"{Procedures}?{filter}");

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal([field], refused.Fields);
    }

    [Fact]
    public async Task TheListIsSearchedFilteredAndGivenInPages()
    {
        var (category, type) = (await CategoryAsync("PUMP"), await WorkTypeAsync());
        await admin.PostAsync(Procedures, new
        {
            code = "B-1",
            title = "Pump",
            sector = "Healthcare",
            subSector = "Clinic",
            assetCategoryId = category,
            workTypeId = type,
        });
        var lift = await admin.PostAsync(Procedures, New("A-1", "Lift"));
        await PublishAsync(lift.Id);
        var old = await admin.PostAsync(Procedures, New("C-1", "Old"));
        await admin.PostAsync($"{Procedures}/{old.Id}/archive", new { version = 1 });

        foreach (var (query, codes) in new (string, string[])[]
        {
            ("", ["A-1", "C-1", "B-1"]),
            ("search=pum", ["B-1"]),
            ("search=a-1", ["A-1"]),
            ("sector=Healthcare", ["B-1"]),
            ("subSector=Clinic", ["B-1"]),
            ($"assetCategoryId={category}", ["B-1"]),
            ($"workTypeId={type}", ["B-1"]),
            ("active=false", ["C-1"]),
            ("published=true", ["A-1"]),
            ("published=false&active=true", ["B-1"]),
            ("page=2&pageSize=2", ["B-1"]),
        })
        {
            Assert.Equal(codes, Codes(await admin.ReadAsync($"{Procedures}?{query}")));
        }

        Assert.Equal(3, (await admin.ReadAsync($"{Procedures}?page=2&pageSize=2")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task TwoPeopleDoNotOverwriteTheSameProcedure()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;

        var saved = await admin.PutAsync($"{Procedures}/{id}/draft", Draft(1));
        Answer[] late =
        [
            await admin.PutAsync($"{Procedures}/{id}/draft", Draft(1)),
            await admin.PutAsync($"{Procedures}/{id}", Change(1, "P-1", "Late")),
            await admin.PostAsync($"{Procedures}/{id}/publish", new { version = 1 }),
            await admin.PostAsync($"{Procedures}/{id}/archive", new { version = 1 }),
        ];

        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.Equal(2, saved.Version);
        Assert.All(late, answer => Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), answer.Refusal));
    }

    [Fact]
    public async Task OfTwoPeopleWhoPublishAtTheSameMomentOneIsRefused()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await admin.PutAsync($"{Procedures}/{id}/draft", Draft(1));

        var answers = await Task.WhenAll(Enumerable.Range(0, 2).Select(
            _ => admin.PostAsync($"{Procedures}/{id}/publish", new { version = 2 })));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        var refused = Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), refused.Refusal);
        Assert.Equal([1], Numbers(await admin.ReadAsync($"{Procedures}/{id}/versions")));
    }

    [Fact]
    public async Task ASaveAndAPublishAtTheSameMomentDoNotMix()
    {
        const string Changed = "Is the pump off?";
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await admin.PutAsync($"{Procedures}/{id}/draft", Draft(1));

        var answers = await Task.WhenAll(
            admin.PutAsync($"{Procedures}/{id}/draft", Draft(2, Changed)),
            admin.PostAsync($"{Procedures}/{id}/publish", new { version = 2 }));

        var isSaved = answers[0].Status == HttpStatusCode.OK;
        Assert.Equal(HttpStatusCode.OK, answers[isSaved ? 0 : 1].Status);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), answers[isSaved ? 1 : 0].Refusal);
        Assert.Equal(isSaved ? Changed : "Is the unit off?", await FirstLabelAsync(id));
        Assert.Equal(isSaved ? [] : [1], Numbers(await admin.ReadAsync($"{Procedures}/{id}/versions")));
        if (!isSaved)
        {
            var version = await admin.ReadAsync($"{Procedures}/{id}/versions/1");
            Assert.Contains("Is the unit off?", version.GetRawText(), StringComparison.Ordinal);
        }
    }

    /// <summary>Letters of three bytes. The gateway has the same limit, and `web/live/limits.spec.ts` tries it there.</summary>
    [Fact]
    public async Task ADraftOfTheLargestSizeIsTaken()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        var fields = Enumerable.Range(1, 235).Select(number => new
        {
            type = "text",
            id = new Guid(number, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]),
            phase = "Work",
            label = "Remarks",
            instructions = new string('\uD55C', ProcedureLimits.LongestInstructions),
        });
        var section = new { id = Guid.NewGuid(), title = "Filter", code = "F-7", number = "3.1", fields };

        var saved = await admin.PutAsync(
            $"{Procedures}/{id}/draft", new { version = 1, definition = new { sections = new[] { section } } });

        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.Empty(Faults(saved.Body));
        var stored = saved.Body.GetProperty("definition").GetProperty("sections")[0];
        Assert.Equal("F-7", stored.GetProperty("code").GetString());
        Assert.Equal("3.1", stored.GetProperty("number").GetString());
    }

    [Fact]
    public async Task TheApiAndTheGatewayHaveTheSameLimitForADraft()
    {
        var endpoint = Assert.Single(
            api.Services.GetRequiredService<EndpointDataSource>().Endpoints,
            endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "SaveProcedureDraft");
        var gateway = await File.ReadAllTextAsync(
            RepositoryFile.Locate("deploy/Caddyfile"), TestContext.Current.CancellationToken);

        Assert.Equal(
            ProcedureLimits.LargestDraftRequest,
            endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize);
        Assert.Contains($"max_size {ProcedureLimits.LargestDraftRequest / 1000}KB", gateway, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADraftWithTooManyOptionsIsRefused()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        var options = Enumerable.Range(1, ProcedureLimits.MostOptions + 1)
            .Select(_ => new { id = Guid.NewGuid(), label = "Grey" });
        var field = new { type = "singleChoice", id = Question, phase = "Work", label = "Colour", options };
        var section = new { id = Guid.NewGuid(), title = "Filter", fields = new[] { field } };

        var refused = await admin.PutAsync(
            $"{Procedures}/{id}/draft", new { version = 1, definition = new { sections = new[] { section } } });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(["definition"], refused.Fields);
    }

    [Fact]
    public async Task AProcedureWithAPictureIsKeptAsADraftButNotPublished()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        var field = new { type = "picture", id = Question, phase = "Work", label = "Where it is", fileId = Guid.NewGuid() };
        var section = new { id = Guid.NewGuid(), title = "Filter", fields = new[] { field } };

        var saved = await admin.PutAsync(
            $"{Procedures}/{id}/draft", new { version = 1, definition = new { sections = new[] { section } } });
        var published = await admin.PostAsync($"{Procedures}/{id}/publish", new { version = 2 });

        Assert.Equal(["PictureNotStored"], Faults(saved.Body));
        Assert.Equal((HttpStatusCode.Conflict, "procedure.has_faults"), published.Refusal);
    }

    [Fact]
    public async Task ADraftThatWasReadCanBeSentBackAsItIs()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await admin.PutAsync($"{Procedures}/{id}/draft", Draft(1));
        var read = await admin.ReadAsync($"{Procedures}/{id}/draft");

        var again = await admin.PutAsync(
            $"{Procedures}/{id}/draft", new { version = 2, definition = read.GetProperty("definition") });

        Assert.Equal(HttpStatusCode.OK, again.Status);
        Assert.Equal(read.GetProperty("definition").GetRawText(), again.Body.GetProperty("definition").GetRawText());
        Assert.Equal([Question, Reason], read.GetProperty("definition").GetProperty("sections")[0].GetProperty("fields")
            .EnumerateArray().Select(field => field.GetProperty("id").GetString()));
        Assert.Empty(Faults(read));
    }

    [Theory]
    [InlineData("\"label\"", "\"lable\"")]
    [InlineData("\"yesNo\"", "\"maybe\"")]
    [InlineData("\"type\":\"yesNo\",", "")]
    [InlineData("\"Start\"", "\"Later\"")]
    [InlineData("\"Start\"", "0")]
    public async Task ADraftWithSomethingUnknownIsRefused(string known, string changed)
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        var text = Definition().ToJsonString();
        Assert.Contains(known, text, StringComparison.Ordinal);

        var refused = await admin.PutAsync($"{Procedures}/{id}/draft", new
        {
            version = 1,
            definition = JsonNode.Parse(text.Replace(known, changed, StringComparison.Ordinal)),
        });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(1, (await admin.GetAsync($"{Procedures}/{id}")).Version);
    }

    [Fact]
    public async Task ADraftWithFaultsIsKeptButNotPublished()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        var definition = Definition();
        definition["sections"]![0]!["fields"]![1]!["requiredWhen"]!["fieldId"] = Reason;

        var saved = await admin.PutAsync($"{Procedures}/{id}/draft", new { version = 1, definition });
        var published = await admin.PostAsync($"{Procedures}/{id}/publish", new { version = 2 });
        var preview = await admin.PostAsync($"{Procedures}/{id}/draft/preview", new { answers = Array.Empty<object>() });

        Assert.Equal(HttpStatusCode.OK, saved.Status);
        Assert.NotEmpty(Faults(saved.Body));
        Assert.Equal((HttpStatusCode.Conflict, "procedure.has_faults"), published.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "procedure.has_faults"), preview.Refusal);
        Assert.Empty(Numbers(await admin.ReadAsync($"{Procedures}/{id}/versions")));
        Assert.Equal(2, (await admin.GetAsync($"{Procedures}/{id}")).Version);
    }

    [Fact]
    public async Task ANewVersionLeavesTheEarlierOneAsItWas()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        var first = (await admin.ReadAsync($"{Procedures}/{id}/versions/1")).GetRawText();

        var definition = Definition();
        definition["sections"]![0]!["fields"]![0]!["label"] = "Is the pump off?";
        await admin.PutAsync($"{Procedures}/{id}", Change(3, "P-1", "Pump and motor"));
        await admin.PutAsync($"{Procedures}/{id}/draft", new { version = 4, definition });
        var published = await admin.PostAsync($"{Procedures}/{id}/publish", new { version = 5 });
        var second = await admin.ReadAsync($"{Procedures}/{id}/versions/2");

        Assert.Equal(2, published.Body.GetProperty("publishedNumber").GetInt32());
        Assert.Equal(first, (await admin.ReadAsync($"{Procedures}/{id}/versions/1")).GetRawText());
        Assert.Contains("Is the unit off?", first, StringComparison.Ordinal);
        Assert.Equal("Pump and motor", second.GetProperty("title").GetString());
        Assert.Contains("Is the pump off?", second.GetRawText(), StringComparison.Ordinal);
        Assert.Equal([2, 1], Numbers(await admin.ReadAsync($"{Procedures}/{id}/versions")));
        Assert.Equal([1], Numbers(await admin.ReadAsync($"{Procedures}/{id}/versions?page=2&pageSize=1")));
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (await admin.GetAsync($"{Procedures}/{id}/versions/3")).Refusal);
    }

    [Fact]
    public async Task ACopyGoesItsOwnWay()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        var changed = Definition();
        changed["sections"]![0]!["fields"]![0]!["label"] = "Changed later";
        await admin.PutAsync($"{Procedures}/{id}/draft", new { version = 3, definition = changed });

        var ofVersion = await admin.PostAsync($"{Procedures}/{id}/copy", new { code = "P-2", title = "Pump", number = 1 });
        var ofDraft = await admin.PostAsync($"{Procedures}/{id}/copy", new { code = "P-3", title = "Pump" });
        var ofNothing = await admin.PostAsync($"{Procedures}/{id}/copy", new { code = "P-4", title = "Pump", number = 2 });
        await admin.PutAsync($"{Procedures}/{id}/draft", Draft(4, "Changed again"));

        Assert.Equal(HttpStatusCode.Created, ofVersion.Status);
        Assert.Equal(JsonValueKind.Null, ofVersion.Body.GetProperty("publishedNumber").ValueKind);
        Assert.Equal("Is the unit off?", await FirstLabelAsync(ofVersion.Id));
        Assert.Equal("Changed later", await FirstLabelAsync(ofDraft.Id));
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), ofNothing.Refusal);
    }

    [Fact]
    public async Task AnArchivedProcedureStaysAsItIsUntilItIsBroughtBack()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);

        var archived = await admin.PostAsync($"{Procedures}/{id}/archive", new { version = 3 });
        Answer[] refused =
        [
            await admin.PutAsync($"{Procedures}/{id}", Change(4, "P-1", "Pump")),
            await admin.PutAsync($"{Procedures}/{id}/draft", Draft(4)),
            await admin.PostAsync($"{Procedures}/{id}/publish", new { version = 4 }),
        ];
        var version = await admin.GetAsync($"{Procedures}/{id}/versions/1");
        var back = await admin.PostAsync($"{Procedures}/{id}/activate", new { version = 4 });
        var saved = await admin.PutAsync($"{Procedures}/{id}/draft", Draft(5));

        Assert.False(archived.Body.GetProperty("isActive").GetBoolean());
        Assert.All(refused, answer => Assert.Equal((HttpStatusCode.Conflict, "procedure.archived"), answer.Refusal));
        Assert.Equal(HttpStatusCode.OK, version.Status);
        Assert.True(back.Body.GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, saved.Status);
    }

    [Fact]
    public async Task APreviewAnswersLikeTheVersionAndStoresNothing()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        var before = await StateAsync();
        var answers = new object[]
        {
            new { fieldId = Question, type = "boolean", value = false },
            new { fieldId = Unknown, type = "text", value = "?" },
        };

        var draft = await admin.PostAsync($"{Procedures}/{id}/draft/preview", new { answers });
        var version = await admin.PostAsync($"{Procedures}/{id}/versions/1/preview", new { answers });
        var other = await admin.PostAsync($"{Procedures}/{id}/versions/1/preview", new
        {
            answers = new object[] { new { type = "boolean", fieldId = Question, value = true } },
        });

        Assert.Equal(HttpStatusCode.OK, draft.Status);
        Assert.Equal(draft.Body.GetRawText(), version.Body.GetRawText());
        var reason = version.Body.GetProperty("fields")[1];
        Assert.Equal(Reason, reason.GetProperty("fieldId").GetString());
        Assert.True(reason.GetProperty("isRequired").GetBoolean());
        Assert.Equal("Missing", reason.GetProperty("fault").GetString());
        Assert.Equal([Unknown], version.Body.GetProperty("unknownFieldIds").EnumerateArray().Select(row => row.GetString()));
        Assert.False(other.Body.GetProperty("fields")[1].GetProperty("isRequired").GetBoolean());
        Assert.Equal(before, await StateAsync());
    }

    [Fact]
    public async Task AnswersThatCannotBeReadAreRefused()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        object?[] wrong =
        [
            null, new { }, new { answers = (object?)null }, new { answers = new object?[] { null } },
            new { answers = new object[] { new { fieldId = Question, value = true } } },
            new { answers = new object[] { new { type = "boolean", fieldId = Question, value = true, extra = 1 } } },
        ];

        foreach (var body in wrong)
        {
            var refused = await admin.PostAsync($"{Procedures}/{id}/versions/1/preview", body!);
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        }
    }

    [Fact]
    public async Task APlannerReadsOnlyWhatIsPublished()
    {
        var hidden = (await admin.PostAsync(Procedures, New("P-1", "Draft only"))).Id;
        var id = (await admin.PostAsync(Procedures, New("P-2", "Pump"))).Id;
        await PublishAsync(id);
        var planner = await SignInAsync("planner", Role.Planner);
        var none = new { answers = Array.Empty<object>() };

        Assert.Equal(["P-2"], Codes(await planner.ReadAsync(Procedures)));
        Assert.Empty(Codes(await planner.ReadAsync($"{Procedures}?published=false")));
        Assert.Equal(HttpStatusCode.OK, (await planner.GetAsync($"{Procedures}/{id}")).Status);
        Assert.Equal(HttpStatusCode.OK, (await planner.GetAsync($"{Procedures}/{id}/versions/1")).Status);
        Assert.Equal(HttpStatusCode.OK, (await planner.PostAsync($"{Procedures}/{id}/versions/1/preview", none)).Status);
        Answer[] missing =
        [
            await planner.GetAsync($"{Procedures}/{hidden}"),
            await planner.GetAsync($"{Procedures}/{hidden}/versions"),
            await planner.GetAsync($"{Procedures}/{hidden}/versions/1"),
        ];
        Assert.All(missing, answer => Assert.Equal((HttpStatusCode.NotFound, "not_found"), answer.Refusal));
        Answer[] forbidden =
        [
            await planner.GetAsync($"{Procedures}/{id}/draft"),
            await planner.PostAsync($"{Procedures}/{id}/draft/preview", none),
            await planner.PostAsync(Procedures, New("P-3", "Pump")),
            await planner.PutAsync($"{Procedures}/{id}", Change(3, "P-2", "Pump")),
            await planner.PutAsync($"{Procedures}/{id}/draft", Draft(3)),
            await planner.PostAsync($"{Procedures}/{id}/publish", new { version = 3 }),
            await planner.PostAsync($"{Procedures}/{id}/copy", new { code = "P-3", title = "Pump" }),
            await planner.PostAsync($"{Procedures}/{id}/archive", new { version = 3 }),
            await planner.PostAsync($"{Procedures}/{id}/activate", new { version = 3 }),
        ];
        Assert.All(forbidden, answer => Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), answer.Refusal));
    }

    /// <summary>The library belongs to the organization, so it does not matter in which facility a person plans.</summary>
    [Fact]
    public async Task APlannerOfOneFacilityReadsTheLibraryAndDoesNotWriteIt()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        var person = await SignInAsync("person", Role.Requester);
        var before = await person.GetAsync(Procedures);
        await organization.GrantAsync(
            await admin.MemberAsync($"person@{organization.Slug}.test"), await admin.AddFacilityAsync("SECOND"), Role.Planner);

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), before.Refusal);
        Assert.Equal(["P-1"], Codes(await person.ReadAsync(Procedures)));
        Assert.Equal(HttpStatusCode.OK, (await person.GetAsync($"{Procedures}/{id}/versions/1")).Status);
        Assert.Equal(
            (HttpStatusCode.Forbidden, "auth.forbidden"), (await person.PutAsync($"{Procedures}/{id}/draft", Draft(3))).Refusal);
    }

    /// <summary>A person without the right learns nothing about the body, because nobody reads it.</summary>
    [Fact]
    public async Task TheRightIsCheckedBeforeTheBody()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        var planner = await SignInAsync("planner", Role.Planner);
        var requester = await SignInAsync("requester", Role.Requester);
        var broken = new { version = "x", definition = 1, answers = 1 };

        Answer[] forbidden =
        [
            await planner.PutAsync($"{Procedures}/{id}/draft", broken),
            await planner.PostAsync($"{Procedures}/{id}/draft/preview", broken),
            await requester.PostAsync($"{Procedures}/{id}/versions/1/preview", broken),
        ];

        Assert.All(forbidden, answer => Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), answer.Refusal));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsync($"{Procedures}/{id}/draft", broken)).Status);
    }

    [Theory]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task WhoDoesNotPlanWorkDoesNotReadTheLibrary(Role role)
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        var person = await SignInAsync("person", role);

        foreach (var path in new[] { "", $"/{id}", $"/{id}/draft", $"/{id}/versions", $"/{id}/versions/1" })
        {
            Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), (await person.GetAsync(Procedures + path)).Refusal);
        }
    }

    [Fact]
    public async Task ARepeatedRequestIsCarriedOutOnce()
    {
        var created = await admin.PostAsync(Procedures, New("P-1", "Pump"), "create");
        var twice = await admin.PostAsync(Procedures, New("P-1", "Pump"), "create");
        await admin.PutAsync($"{Procedures}/{created.Id}/draft", Draft(1));
        await admin.PostAsync($"{Procedures}/{created.Id}/publish", new { version = 2 }, "publish");
        var published = await admin.PostAsync($"{Procedures}/{created.Id}/publish", new { version = 2 }, "publish");
        await admin.PostAsync($"{Procedures}/{created.Id}/copy", new { code = "P-2", title = "Pump" }, "copy");
        var copied = await admin.PostAsync($"{Procedures}/{created.Id}/copy", new { code = "P-2", title = "Pump" }, "copy");

        Assert.All(
            [twice, published, copied],
            answer => Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), answer.Refusal));
        Assert.Equal([1], Numbers(await admin.ReadAsync($"{Procedures}/{created.Id}/versions")));
    }

    [Fact]
    public async Task EveryChangeIsInTheAuditTrail()
    {
        var id = (await admin.PostAsync(Procedures, New("P-1", "Pump"))).Id;
        await PublishAsync(id);
        await admin.PutAsync($"{Procedures}/{id}", Change(3, "P-1", "Pumps"));
        await admin.PostAsync($"{Procedures}/{id}/archive", new { version = 4 });
        await admin.PostAsync($"{Procedures}/{id}/activate", new { version = 5 });
        await admin.PostAsync($"{Procedures}/{id}/copy", new { code = "P-2", title = "Pump" });

        Assert.Equal(
            "procedure.activated procedure.archived procedure.copied procedure.created procedure.draft_saved "
            + "procedure.published procedure.updated",
            await organization.ExecuteAsync(
                "SELECT string_agg(action, ' ' ORDER BY action COLLATE \"C\") FROM platform.audit_events "
                + "WHERE tenant_id = $1 AND subject_type = 'procedure'", organization.Id));
    }

    private static object New(string code, string title) => new { code, title };

    private static object Change(int version, string code, string title) => new { version, code, title };

    private static object Draft(int version, string label = "Is the unit off?")
    {
        var definition = Definition();
        definition["sections"]![0]!["fields"]![0]!["label"] = label;
        return new { version, definition };
    }

    /// <summary>A question, and a reason that is required after the answer "no".</summary>
    private static JsonNode Definition() => JsonNode.Parse(
        $$$"""
        {"sections":[{"id":"00000100-0000-0000-0000-000000000001","title":"Before the work","fields":[
            {"type":"yesNo","id":"{{{Question}}}","phase":"Start","label":"Is the unit off?","isRequired":true},
            {"type":"text","id":"{{{Reason}}}","itemCode":"R-1","phase":"Work","label":"Why not?",
                "requiredWhen":{"type":"boolean","fieldId":"{{{Question}}}","value":false}}]}]}
        """)!;

    private static IEnumerable<string?> Codes(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("code").GetString());

    private static IEnumerable<int> Numbers(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("number").GetInt32());

    private static IEnumerable<string?> Faults(JsonElement draft) =>
        draft.GetProperty("faults").EnumerateArray().Select(fault => fault.GetProperty("kind").GetString());

    /// <summary>Saves the sample as the draft of a new procedure and publishes it. The procedure has version 3 then.</summary>
    private async Task PublishAsync(Guid id)
    {
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsync($"{Procedures}/{id}/draft", Draft(1))).Status);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"{Procedures}/{id}/publish", new { version = 2 })).Status);
    }

    private async Task<string?> FirstLabelAsync(Guid id) =>
        (await admin.ReadAsync($"{Procedures}/{id}/draft")).GetProperty("definition").GetProperty("sections")[0]
        .GetProperty("fields")[0].GetProperty("label").GetString();

    private async Task<Guid> CategoryAsync(string code)
    {
        var created = await admin.PostAsync("asset-categories", new { code, name = code });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<Guid> WorkTypeAsync() => (Guid)(await organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'inspection'", organization.Id))!;

    private async Task StopUsingMarksAsync(Guid category)
    {
        var closed = await admin.PostAsync($"asset-categories/{category}/deactivate", new { version = 1 });
        Assert.Equal(HttpStatusCode.OK, closed.Status);
        await organization.ExecuteAsync(
            "UPDATE org.work_types SET is_active = false WHERE tenant_id = $1 AND key = 'inspection'", organization.Id);
    }

    /// <summary>Everything that a preview could leave behind, as one text.</summary>
    private Task<object?> StateAsync() => organization.ExecuteAsync(
        """
        SELECT concat((SELECT string_agg(p::text, ' ' ORDER BY id) FROM org.procedures p WHERE tenant_id = $1),
            (SELECT count(*) FROM org.procedure_versions WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM org.work_orders WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM org.files WHERE tenant_id = $1), '/',
            (SELECT count(*) FROM org.notifications WHERE tenant_id = $1), '/',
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
