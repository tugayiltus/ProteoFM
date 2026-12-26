using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.IntegrationTests;

/// <summary>The files that explain a procedure: who has them, who reads them, and what keeps them.</summary>
[Collection(nameof(RunsAlone))]
public sealed class ProcedureFileTests(DatabaseFixture database, StorageFixture storage)
    : FileUpkeepTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Pdf = "application/pdf";
    private const string Jpeg = "image/jpeg";
    private const string Mp4 = "video/mp4";
    private const string Field = "00000001-0000-0000-0000-000000000001";

    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    private static readonly (HttpStatusCode, string?) InUse = (HttpStatusCode.Conflict, "procedure.file_in_use");
    private static readonly (HttpStatusCode, string?) HasFaults = (HttpStatusCode.Conflict, "procedure.has_faults");

    [Fact]
    public async Task AStepWithAllItsContentsIsPublished()
    {
        var id = await CreateAsync();
        var picture = await AddAsync(id, "a.jpg", Jpeg, TestImages.Photo());
        var document = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        var video = await AddAsync(id, "a.mp4", Mp4, Film());
        await Organization.PassFilesAsync();
        var member = await Admin.MemberAsync($"admin@{Organization.Slug}.test");
        var asset = await ReadAsync("SELECT id FROM org.assets WHERE tenant_id = $1", Organization.Id);

        var saved = await SaveAsync(id, 1, new
        {
            type = "picture",
            id = Field,
            phase = "Work",
            label = "Where it is",
            fileId = picture.Id,
            responsibleId = member,
            note = "Two people.",
            webAddress = "https://example.test/manual",
            documentId = document.Id,
            videoId = video.Id,
            assetId = asset,
        });
        var published = await PublishAsync(id, 2);
        var version = await Admin.ReadAsync($"procedures/{id}/versions/1");

        Assert.Empty(Faults(saved.Body));
        Assert.Equal(HttpStatusCode.OK, published.Status);
        Assert.Equal([picture.Id, document.Id, video.Id], Ids(version.GetProperty("files")));
        Assert.Equal(
            saved.Body.GetProperty("definition").GetRawText(), version.GetProperty("definition").GetRawText());
        Assert.Equal([video.Id, document.Id, picture.Id], Ids(await FilesAsync(id)));
        foreach (var file in new[] { picture, document, video })
        {
            Assert.Equal(HttpStatusCode.OK, await OpenAsync(file.Id));
        }

        Assert.Equal(3L, await CountAsync("procedure.file_added", id));
    }

    [Fact]
    public async Task TheContentDecidesWhatAFileIs()
    {
        var id = await CreateAsync();
        (HttpStatusCode, string?) wrong = (HttpStatusCode.BadRequest, "file.type");

        Assert.Equal(wrong, (await AddAsync(id, "a.mp4", Mp4, Encoding.ASCII.GetBytes(Harmless))).Refusal);
        Assert.Equal(wrong, (await AddAsync(id, "a.mp4", Mp4, Film("soun"))).Refusal);
        Assert.Equal(wrong, (await AddAsync(id, "a.pdf", Pdf, Film())).Refusal);
        Assert.Equal(wrong, (await AddAsync(id, "a.webm", "video/webm", Film())).Refusal);
        Assert.Equal(wrong, (await AddAsync(id, "a.m4a", "audio/mp4", Film("soun"))).Refusal);
        var asset = await ReadAsync("SELECT id FROM org.assets WHERE tenant_id = $1", Organization.Id);
        Assert.Equal(wrong, (await SendAsync(Admin, $"assets/{asset}/files", "a.mp4", Mp4, Film())).Refusal);
        Assert.Equal(0L, await ReadAsync("SELECT count(*) FROM org.files WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task AFileThatIsNotCleanKeepsTheDraftFromBeingPublished()
    {
        var id = await CreateAsync();
        var file = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmful));

        var saved = await SaveAsync(id, 1, WithDocument(file.Id));
        var waiting = await PublishAsync(id, 2);
        await ScanAllAsync();
        var refused = await PublishAsync(id, 2);

        Assert.Equal(["FileNotClean"], Faults(saved.Body));
        Assert.Equal((HasFaults, HasFaults), (waiting.Refusal, refused.Refusal));
        Assert.Equal(["FileNotClean"], Faults(await Admin.ReadAsync($"procedures/{id}/draft")));
        Assert.Equal(
            (HttpStatusCode.Conflict, "file.scan_refused"), (await Admin.GetAsync($"files/{file.Id}/content")).Refusal);
    }

    /// <summary>The clean-up takes the link with the file. The draft stays and says what is missing.</summary>
    [Fact]
    public async Task ARefusedFileGoesAfterTheQuarantine()
    {
        var id = await CreateAsync();
        var harmful = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmful));
        var harmless = await AddAsync(id, "b.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await SaveAsync(id, 1, WithDocument(harmful.Id));
        await ScanAllAsync();

        Api.Clock.Advance(TimeSpan.FromDays(29));
        await CleanUpAsync();
        Assert.Equal(2L, await LinksAsync());

        Api.Clock.Advance(TimeSpan.FromDays(2));
        await CleanUpAsync();
        await SignInAsync();

        Assert.Equal(1L, await LinksAsync());
        Assert.Equal([KeyOf(harmless.Id)], await Storage.ListAsync(Organization.Id));
        Assert.Equal([harmless.Id], Ids(await FilesAsync(id)));
        Assert.Equal(["FileNotStored"], Faults(await Admin.ReadAsync($"procedures/{id}/draft")));
    }

    /// <summary>Not even a file that waited for longer than anything takes to upload is taken for one without a record.</summary>
    [Fact]
    public async Task TheCleanUpLeavesTheFilesOfAProcedure()
    {
        var id = await CreateAsync();
        var used = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        var spare = await AddAsync(id, "b.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await ScanAllAsync();
        await SaveAsync(id, 1, WithDocument(used.Id));
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(id, 2)).Status);

        Api.Clock.Advance(TimeSpan.FromDays(90));
        await CleanUpAsync();
        await SignInAsync();

        Assert.Equal(new[] { KeyOf(used.Id), KeyOf(spare.Id) }.Order(), (await Storage.ListAsync(Organization.Id)).Order());
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(used.Id));
    }

    [Fact]
    public async Task AFileOfAnotherProcedureOrOrganizationCannotBePublished()
    {
        var id = await CreateAsync();
        var second = await CreateAsync("P-2");
        var elsewhere = await AddAsync(second, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        var ofAsset = await UploadAsync();
        var other = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(other);
        var stranger = new OrganizationClient(browser, other);
        var procedure = (await stranger.PostAsync("procedures", new { code = "P-1", title = "Pump" })).Id;
        var foreign = await SendAsync(
            stranger, $"procedures/{procedure}/files", "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await Organization.PassFilesAsync();
        await other.PassFilesAsync();

        var version = 1;
        foreach (var file in new[] { elsewhere.Id, ofAsset, foreign.Id, Guid.NewGuid() })
        {
            Assert.Equal(["FileNotStored"], Faults((await SaveAsync(id, version, WithDocument(file))).Body));
            version++;
            Assert.Equal(HasFaults, (await PublishAsync(id, version)).Refusal);
        }

        Assert.Equal(NotFound, (await Admin.DeleteAsync($"procedures/{id}/files/{elsewhere.Id}")).Refusal);
    }

    /// <summary>The person, the asset and the file of another organization look like ones that are not there.</summary>
    [Fact]
    public async Task APersonOrAnAssetOfAnotherOrganizationIsUnknown()
    {
        var id = await CreateAsync();
        var other = await TestOrganization.CreateAsync(Database);
        await IsolationSeed.FillAsync(other);
        var asset = await other.ExecuteAsync("SELECT id FROM org.assets WHERE tenant_id = $1", other.Id);
        var member = await other.ExecuteAsync("SELECT id FROM identity.memberships WHERE tenant_id = $1 LIMIT 1", other.Id);

        var saved = await SaveAsync(id, 1, new
        {
            type = "text",
            id = Field,
            phase = "Work",
            label = "Remarks",
            responsibleId = member,
            assetId = asset,
        });

        Assert.Equal(["UnknownPerson", "UnknownAsset"], Faults(saved.Body));
        Assert.Equal(HasFaults, (await PublishAsync(id, 2)).Refusal);
    }

    [Fact]
    public async Task AFileInUseCannotBeDeletedAndAnotherOneCan()
    {
        var id = await CreateAsync();
        var first = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        var second = await AddAsync(id, "b.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await Organization.PassFilesAsync();

        await SaveAsync(id, 1, WithDocument(first.Id));
        Assert.Equal(InUse, (await DeleteAsync(id, first.Id)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(id, 2)).Status);
        await SaveAsync(id, 3, WithDocument(second.Id));

        // The draft has left it, but the version has not.
        Assert.Equal(InUse, (await DeleteAsync(id, first.Id)).Refusal);
        await SaveAsync(id, 4, WithDocument(first.Id));
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(id, second.Id)).Status);
        await DeliverAsync();
        await CleanUpAsync();

        Assert.Equal([KeyOf(first.Id)], await Storage.ListAsync(Organization.Id));
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(first.Id));
        Assert.Equal(NotFound, (await DeleteAsync(id, second.Id)).Refusal);
        Assert.Equal(NotFound, (await Admin.DeleteAsync($"files/{first.Id}")).Refusal);
        Assert.Equal(1L, await CountAsync("procedure.file_deleted", id));
    }

    /// <summary>Either the version has the file and it opens, or nothing was published and the file is gone.</summary>
    [Fact]
    public async Task ADeletionWhileTheDraftIsPublishedLosesNoFile()
    {
        for (var round = 0; round < 5; round++)
        {
            var id = await CreateAsync($"P-{round}");
            var file = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
            await Organization.PassFilesAsync();
            await SaveAsync(id, 1, WithDocument(file.Id));

            var publishing = PublishAsync(id, 2);
            await SaveAsync(id, 2, new { type = "text", id = Field, phase = "Work", label = "Remarks" });
            var deletion = await DeleteAsync(id, file.Id);

            if ((await publishing).Status == HttpStatusCode.OK)
            {
                Assert.Equal(InUse, deletion.Refusal);
                Assert.Equal(HttpStatusCode.OK, await OpenAsync(file.Id));
            }
            else
            {
                Assert.Equal(HttpStatusCode.NoContent, deletion.Status);
            }
        }
    }

    /// <summary>Whichever comes first, the draft never looks sound while its file is gone.</summary>
    [Fact]
    public async Task ADeletionWhileTheDraftIsSavedIsNoticed()
    {
        for (var round = 0; round < 5; round++)
        {
            var id = await CreateAsync($"P-{round}");
            var file = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
            await Organization.PassFilesAsync();

            var answers = await Task.WhenAll(SaveAsync(id, 1, WithDocument(file.Id)), DeleteAsync(id, file.Id));

            Assert.Equal(HttpStatusCode.OK, answers[0].Status);
            var isDeleted = answers[1].Status == HttpStatusCode.NoContent;
            Assert.True(isDeleted || answers[1].Refusal == InUse);
            Assert.Equal(isDeleted ? ["FileNotStored"] : [], Faults(answers[0].Body));
        }
    }

    [Fact]
    public async Task ACopyKeepsTheFilesWithoutItsSource()
    {
        var id = await CreateAsync();
        var file = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        var unused = await AddAsync(id, "b.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await Organization.PassFilesAsync();
        var member = await Admin.MemberAsync($"admin@{Organization.Slug}.test");
        await SaveAsync(id, 1, new
        {
            type = "text",
            id = Field,
            phase = "Work",
            label = "Remarks",
            documentId = file.Id,
            responsibleId = member,
        });

        var copy = await Admin.PostAsync($"procedures/{id}/copy", new { code = "P-2", title = "Pump" });
        await SaveAsync(id, 2, new { type = "text", id = Field, phase = "Work", label = "Remarks" });
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(id, file.Id)).Status);
        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(id, unused.Id)).Status);
        Assert.Equal(
            HttpStatusCode.OK, (await Admin.PostAsync($"procedures/{id}/archive", new { version = 3 })).Status);
        await DeliverAsync();
        await CleanUpAsync();
        var draft = await Admin.ReadAsync($"procedures/{copy.Id}/draft");

        Assert.Equal([file.Id], Ids(await FilesAsync(copy.Id)));
        Assert.Empty(Faults(draft));
        Assert.DoesNotContain(member.ToString(), draft.GetRawText(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(copy.Id, 1)).Status);
        Assert.Equal([KeyOf(file.Id)], await Storage.ListAsync(Organization.Id));
        Assert.Equal(HttpStatusCode.OK, await OpenAsync(file.Id));
    }

    [Fact]
    public async Task TwoProceduresThatGiveUpAFileAtTheSameMomentLeaveNothingBehind()
    {
        var id = await CreateAsync();
        var file = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await SaveAsync(id, 1, WithDocument(file.Id));
        var copy = (await Admin.PostAsync($"procedures/{id}/copy", new { code = "P-2", title = "Pump" })).Id;
        var plain = new { type = "text", id = Field, phase = "Work", label = "Remarks" };
        await SaveAsync(id, 2, plain);
        await SaveAsync(copy, 1, plain);

        var answers = await Task.WhenAll(DeleteAsync(id, file.Id), DeleteAsync(copy, file.Id));
        await DeliverAsync();
        await CleanUpAsync();

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NoContent, answer.Status));
        Assert.Equal(0L, await ReadAsync("SELECT count(*) FROM org.files WHERE id = $1", file.Id));
        Assert.Empty(await Storage.ListAsync(Organization.Id));
    }

    [Fact]
    public async Task OnlyAReaderOfTheVersionReadsItsFiles()
    {
        var id = await CreateAsync();
        var published = await AddAsync(id, "a.jpg", Jpeg, TestImages.Photo());
        var draft = await AddAsync(id, "b.jpg", Jpeg, TestImages.Photo());
        await Organization.PassFilesAsync();
        await SaveAsync(id, 1, new
        {
            type = "picture",
            id = Field,
            phase = "Work",
            label = "Where it is",
            fileId = published.Id,
        });
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(id, 2)).Status);
        using var plannerBrowser = await SignInAsync("planner", Role.Planner);
        using var technicianBrowser = await SignInAsync("technician", Role.Technician);
        using var requesterBrowser = await SignInAsync("requester", Role.Requester);
        using var strangerBrowser = await Api.SignInAsync(await TestOrganization.CreateAsync(Database));
        var planner = new OrganizationClient(plannerBrowser, Organization);

        foreach (var address in new[] { $"files/{published.Id}/content", $"files/{published.Id}/thumbnail" })
        {
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(plannerBrowser, address));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(strangerBrowser, address));
            foreach (var person in new[] { technicianBrowser, requesterBrowser })
            {
                Assert.Equal(NotFound, (await new OrganizationClient(person, Organization).GetAsync(address)).Refusal);
            }
        }

        foreach (var person in new[] { plannerBrowser, technicianBrowser, requesterBrowser })
        {
            var client = new OrganizationClient(person, Organization);
            Assert.Equal(NotFound, (await client.GetAsync($"files/{draft.Id}/content")).Refusal);
            Assert.Equal(NotFound, (await client.GetAsync($"files/{Guid.NewGuid()}/content")).Refusal);
            Assert.Equal(NotFound, (await client.DeleteAsync($"files/{published.Id}")).Refusal);
            Assert.Equal(Forbidden, (await client.GetAsync($"procedures/{id}/files")).Refusal);
            Assert.Equal(Forbidden, (await client.DeleteAsync($"procedures/{id}/files/{draft.Id}")).Refusal);
            Assert.Equal(
                Forbidden,
                (await SendAsync(client, $"procedures/{id}/files", "c.jpg", Jpeg, TestImages.Photo())).Refusal);
        }

        // The right counts at the moment of the request, not at the sign-in.
        await Organization.ExecuteAsync(
            "UPDATE identity.role_assignments SET role = 'Requester' WHERE tenant_id = $1 AND role = 'Planner'",
            Organization.Id);
        Assert.Equal(NotFound, (await planner.GetAsync($"files/{published.Id}/content")).Refusal);
    }

    [Fact]
    public async Task AProcedureOfAnotherOrganizationHasNoFiles()
    {
        var id = await CreateAsync();
        var file = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        var other = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(other);
        var stranger = new OrganizationClient(browser, other);

        Assert.Equal(NotFound, (await stranger.GetAsync($"procedures/{id}/files")).Refusal);
        Assert.Equal(NotFound, (await stranger.DeleteAsync($"procedures/{id}/files/{file.Id}")).Refusal);
        Assert.Equal(NotFound, (await stranger.GetAsync($"files/{file.Id}/content")).Refusal);
        Assert.Equal(
            NotFound,
            (await SendAsync(
                stranger, $"procedures/{id}/files", "b.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless))).Refusal);
    }

    [Fact]
    public async Task AnArchivedProcedureKeepsItsFilesAsTheyAre()
    {
        var id = await CreateAsync();
        var file = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await Admin.PostAsync($"procedures/{id}/archive", new { version = 1 });
        (HttpStatusCode, string?) archived = (HttpStatusCode.Conflict, "procedure.archived");

        Assert.Equal(archived, (await AddAsync(id, "b.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless))).Refusal);
        Assert.Equal(archived, (await DeleteAsync(id, file.Id)).Refusal);
        Assert.Equal([file.Id], Ids(await FilesAsync(id)));
    }

    [Fact]
    public async Task TheNumberOfFilesIsLimited()
    {
        var id = await CreateAsync();
        await Organization.ExecuteAsync(
            "WITH file AS (INSERT INTO org.files (tenant_id, id, purpose, name, content_type, size, created_by, created_at, "
            + "action_due_at) SELECT $1, gen_random_uuid(), 'Procedure', 'F', 'application/pdf', 1, gen_random_uuid(), now(), "
            + "'2099-01-01Z' FROM generate_series(2, $3) RETURNING id) "
            + "INSERT INTO org.procedure_files (tenant_id, procedure_id, file_id) SELECT $1, $2, id FROM file",
            Organization.Id, id, ProcedureLimits.MostFiles);

        var answers = await Task.WhenAll(Enumerable.Range(0, 2).Select(
            number => AddAsync(id, $"{number}.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless))));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        var refused = Assert.Single(answers, answer => answer.Status != HttpStatusCode.Created);
        Assert.Equal((HttpStatusCode.Conflict, "procedure.too_many_files"), refused.Refusal);
        Assert.Equal((long)ProcedureLimits.MostFiles, await LinksAsync());
    }

    /// <summary>Work opens the files of its own version: not those of a newer version, and not to a colleague.</summary>
    [Fact]
    public async Task WhoeverSeesWorkOpensTheFilesOfItsVersion()
    {
        var id = await CreateAsync();
        var first = await AddAsync(id, "a.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        var second = await AddAsync(id, "b.pdf", Pdf, Encoding.ASCII.GetBytes(Harmless));
        await Organization.PassFilesAsync();
        await SaveAsync(id, 1, WithDocument(first.Id));
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(id, 2)).Status);
        using var technician = await SignInAsync("technician", Role.Technician);
        using var colleague = await SignInAsync("colleague", Role.Technician);
        var member = await Admin.MemberAsync($"technician@{Organization.Slug}.test");
        var other = await Admin.MemberAsync($"colleague@{Organization.Slug}.test");
        var work = await Admin.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = await ReadAsync(
                "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", Organization.Id),
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assignment = new { assigneeId = member },
            procedure = new { procedureId = id },
        });
        Assert.Equal(HttpStatusCode.Created, work.Status);
        await SaveAsync(id, 3, WithDocument(second.Id));
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync(id, 4)).Status);

        var read = await new OrganizationClient(technician, Organization).ReadAsync($"work-orders/{work.Id}/procedure");

        Assert.Equal([first.Id], Ids(read.GetProperty("files")));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(technician, $"files/{first.Id}/content"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(technician, $"files/{second.Id}/content"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(colleague, $"files/{first.Id}/content"));

        var version = (await Admin.ReadAsync($"work-orders/{work.Id}")).GetProperty("version").GetInt32();
        var moved = await Admin.PutAsync($"work-orders/{work.Id}/assignment", new { version, assigneeId = other });
        Assert.Equal(HttpStatusCode.OK, moved.Status);
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(technician, $"files/{first.Id}/content"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(colleague, $"files/{first.Id}/content"));
    }

    private static object WithDocument(Guid file) =>
        new { type = "text", id = Field, phase = "Work", label = "Remarks", documentId = file };

    private static IEnumerable<string?> Faults(JsonElement draft) =>
        draft.GetProperty("faults").EnumerateArray().Select(fault => fault.GetProperty("kind").GetString());

    private static IEnumerable<Guid> Ids(JsonElement files) =>
        files.EnumerateArray().Select(file => file.GetProperty("id").GetGuid());

    /// <summary>The smallest container with one track. Nobody could play it.</summary>
    private static byte[] Film(string track = "vide") =>
    [
        .. Box("ftyp", "isom"u8),
        .. Box("moov", Box("trak", Box("mdia", Box("hdlr", [.. new byte[8], .. Encoding.ASCII.GetBytes(track), .. new byte[12]])))),
    ];

    private static byte[] Box(string name, ReadOnlySpan<byte> content) =>
        [0, 0, 0, (byte)(content.Length + 8), .. Encoding.ASCII.GetBytes(name), .. content];

    private static async Task<Answer> SendAsync(
        OrganizationClient client, string path, string name, string type, byte[] content)
    {
        using var body = new ByteArrayContent(content) { Headers = { ContentType = new MediaTypeHeaderValue(type) } };
        return await client.PostAsync($"{path}?name={name}", body);
    }

    private async Task<HttpStatusCode> StatusAsync(BrowserClient person, string address)
    {
        using var answer = await person.GetAsync($"/api/v1/orgs/{Organization.Id}/{address}");
        return answer.StatusCode;
    }

    private async Task<Guid> CreateAsync(string code = "P-1")
    {
        var created = await Admin.PostAsync("procedures", new { code, title = "Pump" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private Task<Answer> AddAsync(Guid procedure, string name, string type, byte[] content) =>
        SendAsync(Admin, $"procedures/{procedure}/files", name, type, content);

    private Task<Answer> SaveAsync(Guid id, int version, object field) => Admin.PutAsync($"procedures/{id}/draft", new
    {
        version,
        definition = new { sections = new[] { new { id = Guid.NewGuid(), title = "Filter", fields = new[] { field } } } },
    });

    private Task<Answer> PublishAsync(Guid id, int version) => Admin.PostAsync($"procedures/{id}/publish", new { version });

    private Task<Answer> DeleteAsync(Guid id, Guid file) => Admin.DeleteAsync($"procedures/{id}/files/{file}");

    private async Task<JsonElement> FilesAsync(Guid id) =>
        (await Admin.ReadAsync($"procedures/{id}/files")).GetProperty("items");

    private Task<object?> LinksAsync() =>
        ReadAsync("SELECT count(*) FROM org.procedure_files WHERE tenant_id = $1", Organization.Id);

    private async Task ScanAllAsync()
    {
        while (await ScanAsync() > 0)
        {
        }
    }

    private async Task<BrowserClient> SignInAsync(string name, Role role)
    {
        var email = $"{name}@{Organization.Slug}.test";
        await Organization.AddMemberAsync(email, role);
        return await Api.SignInAsync(Organization, email);
    }
}
