using System.Net;
using System.Text;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ImportTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Locations = "code,name,type,parentCode\n";
    private const string Assets = "code,name,locationCode,categoryCode,criticality,warrantyStartsOn,warrantyEndsOn\n";
    private const string LocationCount = "SELECT count(*) FROM org.locations WHERE tenant_id = $1";

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private ImportClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new ImportClient(await api.SignInAsync(organization), organization);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task APreviewChangesNothingButThePreparation()
    {
        const string Records =
            """
            SELECT concat_ws(' ', (SELECT count(*) FROM org.locations WHERE tenant_id = $1),
                (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1),
                (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1))
            """;
        var before = await organization.ExecuteAsync(Records, organization.Id);

        using var response = await admin.SendAsync(
            "Locations", "code,name,type\nA,One,Building\nB,Two,Area"u8.ToArray());
        var preview = await OrganizationClient.AnswerAsync(Task.FromResult(response));

        Assert.Equal((HttpStatusCode.Created, "Ready"), (preview.Status, ImportClient.StatusOf(preview)));
        Assert.Equal($"{admin.Address}/{preview.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal((2, 0, 0), ImportClient.CountsOf(preview));
        Assert.Equal(before, await organization.ExecuteAsync(Records, organization.Id));
        var read = await admin.Records.GetAsync($"imports/{preview.Id}");
        Assert.Equal(preview.Body.GetRawText(), read.Body.GetRawText());
    }

    [Fact]
    public async Task OneFaultyRowBlocksEverything()
    {
        var preview = await admin.PreviewAsync(
            "Locations", Locations + "A,One,Building,\nB,Two,Area,\nC,Three,Area,NOWHERE");

        var refused = await admin.ApplyAsync(preview);

        Assert.Equal("Blocked", ImportClient.StatusOf(preview));
        Assert.Equal((2, 1, 0), ImportClient.CountsOf(preview));
        Assert.Equal([(3, "parentCode", "import.parent_missing")], ImportClient.IssuesOf(preview));
        Assert.Equal((HttpStatusCode.Conflict, "import.has_errors"), refused.Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync(LocationCount, organization.Id));
        Assert.Equal("3 []", await organization.ExecuteAsync(
            "SELECT string_agg(position || ' ' || data::text, ';') FROM org.import_rows WHERE batch_id = $1",
            preview.Id));
    }

    [Fact]
    public async Task NoValueOfAFaultyFileReachesTheLogTheAnswerOrTheDatabase()
    {
        const string Marker = "Zq7Marker";
        using var logs = new LogRecorder();
        logs.Listen(api.Services);

        var preview = await admin.PreviewAsync(
            "Locations", $"{Locations}{Marker}1,=1+{Marker},{Marker},{Marker}\n{Marker}2,Two,Area,{Marker}3");
        var broken = await admin.PreviewAsync("Locations", $"{Locations}{Marker},\"{Marker}");
        var unknown = await admin.PreviewAsync("Locations", $"{Marker},code,name,type\n1,2,3,Area");
        var report = await admin.ReadTextAsync($"{preview.Id}/errors");

        Assert.Equal((HttpStatusCode.BadRequest, "import.format"), broken.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "import.mapping"), unknown.Refusal);
        Assert.Equal(["columns.1"], unknown.Fields);
        string[] answers =
            [preview.Body.GetRawText(), broken.Body.GetRawText(), unknown.Body.GetRawText(), report];
        Assert.All(answers, text => Assert.DoesNotContain(Marker, text, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM org.import_rows WHERE tenant_id = $1 AND position($2 in data::text || issues::text) > 0",
            organization.Id, Marker));
        Assert.NotEmpty(logs.Lines);
        Assert.DoesNotContain(logs.Lines, line => line.Contains(Marker, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ParentsCanStandBelowTheirChildren()
    {
        await admin.ImportAsync(
            "Locations", Locations + "R1,Room,area,F1\nF1,Floor,Floor,B1\nB1,Building,BUILDING,HQ\nY,Yard,Area,");

        Assert.Equal("B1<HQ F1<B1 R1<F1 Y<HQ", await organization.ExecuteAsync(
            """
            SELECT string_agg(row.code || '<' || coalesce(parent.code, 'HQ'), ' ' ORDER BY row.code)
            FROM org.locations row LEFT JOIN org.locations parent ON parent.id = row.parent_id
            WHERE row.tenant_id = $1
            """, organization.Id));
    }

    [Theory]
    [InlineData("A,One,Area,B\nB,Two,Area,A", 1, "parentCode", "location.cycle")]
    [InlineData("A,One,Area,A", 1, "parentCode", "location.cycle")]
    [InlineData("A,One,Area,\nA,Two,Area,", 2, "code", "import.duplicate")]
    [InlineData("A,One,Area,\nB,Two,Building,A", 2, "parentCode", "location.parent_kind")]
    [InlineData("A,One,Area,missing", 1, "parentCode", "import.parent_missing")]
    [InlineData("A,One,Facility,", 1, "type", "not_supported")]
    [InlineData("A,One,3,", 1, "type", "not_supported")]
    [InlineData("A,,Area,", 1, "name", "required")]
    [InlineData(",One,Area,", 1, "code", "required")]
    [InlineData("A,One,Area", 1, null, "import.column_count")]
    [InlineData("A,One,Area,,", 1, null, "import.column_count")]
    public async Task AFaultyLocationSaysWhy(string rows, int row, string? column, string code)
    {
        var preview = await admin.PreviewAsync("Locations", Locations + rows);

        Assert.Equal("Blocked", ImportClient.StatusOf(preview));
        Assert.Contains((row, column, code), ImportClient.IssuesOf(preview));
        Assert.Contains($"\"{code}\"", await admin.ReadTextAsync($"{preview.Id}/errors?language=de"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AssetsComeWithPlaceCategoryAndAttributes()
    {
        await CategoryAsync(admin, "PUMP", "power");
        await admin.ImportAsync("Locations", Locations + "R1,Room,Area,");

        await admin.ImportAsync(
            "Assets",
            "code;name;locationCode;categoryCode;criticality;brand;warrantyEndsOn;attribute.power\n"
            + "P1;Pump, large;R1;PUMP;high;Example;2030-01-31;5.5\nP2;Pump;HQ;PUMP;Low;;;");

        Assert.Equal("P1:R1:High:Example:2030-01-31:5.5 P2:HQ:Low:::", await organization.ExecuteAsync(
            """
            SELECT string_agg(concat_ws(':', a.code, coalesce(l.code, 'HQ'), a.criticality, coalesce(a.brand, ''),
                coalesce(a.warranty_ends_on::text, ''), coalesce(v.value, '')), ' ' ORDER BY a.code)
            FROM org.assets a LEFT JOIN org.locations l ON l.id = a.location_id
            LEFT JOIN org.asset_attribute_values v ON v.asset_id = a.id
            WHERE a.tenant_id = $1
            """, organization.Id));
        Assert.Equal(2L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND subject_id IN (SELECT id FROM org.assets)",
            organization.Id));
    }

    [Theory]
    [InlineData("P1,Pump,HQ,PUMP,Low,2030-01-02,2030-01-01", "warrantyEndsOn", "asset.warranty_range")]
    [InlineData("P1,Pump,HQ,PUMP,Low,01.02.2030,", "warrantyStartsOn", "import.wrong_date")]
    [InlineData("P1,Pump,HQ,PUMP,Low,2030-02-30,", "warrantyStartsOn", "import.wrong_date")]
    [InlineData("P1,Pump,HQ,FAN,Low,,", "categoryCode", "import.category_missing")]
    [InlineData("P1,Pump,HQ,,Low,,", "categoryCode", "required")]
    [InlineData("P1,Pump,R9,PUMP,Low,,", "locationCode", "import.location_missing")]
    [InlineData("P1,Pump,,PUMP,Low,,", "locationCode", "required")]
    [InlineData("P1,Pump,HQ,PUMP,2,,", "criticality", "not_supported")]
    public async Task AFaultyAssetSaysWhy(string row, string column, string code)
    {
        await CategoryAsync(admin, "PUMP");

        var preview = await admin.PreviewAsync("Assets", Assets + row);

        Assert.Equal("Blocked", ImportClient.StatusOf(preview));
        Assert.Equal([(1, column, code)], ImportClient.IssuesOf(preview));
        Assert.Contains($"\"{code}\"", await admin.ReadTextAsync($"{preview.Id}/errors"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAttributeNeedsItsCategoryAndItsType()
    {
        await CategoryAsync(admin, "PUMP", "power");
        await CategoryAsync(admin, "FAN");

        var preview = await admin.PreviewAsync(
            "Assets",
            "code,name,locationCode,categoryCode,criticality,attribute.power\nP1,Pump,HQ,PUMP,Low,much\nF1,Fan,HQ,FAN,Low,5");

        Assert.Equal(
            [(1, "attribute.power", "not_supported"), (2, "attribute.power", "not_supported")],
            ImportClient.IssuesOf(preview));
    }

    [Fact]
    public async Task ARecordThatExistsStaysAsItIs()
    {
        await admin.ImportAsync("Locations", Locations + "A,One,Building,");

        var preview = await admin.PreviewAsync("Locations", Locations + "A,Other,Area,\nF,Floor,Floor,A\na,Small,Area,");
        var applied = await admin.ApplyAsync(preview);

        Assert.Equal((2, 0, 1), ImportClient.CountsOf(preview));
        Assert.Equal([(1, "code", "location.code_taken")], ImportClient.IssuesOf(preview));
        Assert.True(preview.Body.GetProperty("issues").GetProperty("items")[0].GetProperty("isSkipped").GetBoolean());
        Assert.Equal(HttpStatusCode.Created, applied.Status);
        Assert.Equal("One Building 1", await organization.ExecuteAsync(
            "SELECT concat_ws(' ', name, kind, version) FROM org.locations WHERE tenant_id = $1 AND code = 'A'",
            organization.Id));
    }

    [Fact]
    public async Task AnotherOrganizationIsNeitherSeenNorTouched()
    {
        var other = await TestOrganization.CreateAsync(database);
        var stranger = new ImportClient(await api.SignInAsync(other), other);
        await CategoryAsync(admin, "PUMP");
        await admin.ImportAsync("Locations", Locations + "A,One,Building,");
        var open = await admin.PreviewAsync("Locations", Locations + "B,Two,Building,");

        var same = await stranger.ImportAsync("Locations", Locations + "A,One,Building,");
        var parent = await stranger.PreviewAsync("Locations", Locations + "F,Floor,Floor,B");
        var category = await stranger.PreviewAsync("Assets", Assets + "P1,Pump,HQ,PUMP,Low,,");
        var site = await stranger.PreviewAsync("Locations", Locations + "C,Two,Area,", organization.FacilityId);

        Assert.Equal((1, 0, 0), ImportClient.CountsOf(same));
        Assert.Contains((1, "parentCode", "import.parent_missing"), ImportClient.IssuesOf(parent));
        Assert.Contains((1, "categoryCode", "import.category_missing"), ImportClient.IssuesOf(category));
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), site.Refusal);
        (HttpStatusCode, string?) missing = (HttpStatusCode.NotFound, "import.not_found");
        Assert.Equal(missing, (await stranger.Records.GetAsync($"imports/{open.Id}")).Refusal);
        Assert.Equal(missing, (await stranger.Records.GetAsync($"imports/{open.Id}/errors")).Refusal);
        Assert.Equal(missing, (await stranger.ApplyAsync(open)).Refusal);
        Assert.Equal(1L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Theory]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task OnlyAnAdministratorOfTheOrganizationImports(Role role)
    {
        var email = $"member@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        var member = new ImportClient(await api.SignInAsync(organization, email), organization);
        var open = await admin.PreviewAsync("Locations", Locations + "A,One,Building,");

        Answer[] answers =
        [
            await member.PreviewAsync("Locations", Locations + "B,Two,Building,"), await member.ApplyAsync(open),
            await member.Records.GetAsync($"imports/{open.Id}"),
            await member.Records.GetAsync($"imports/{open.Id}/errors"),
            await member.Records.GetAsync("imports/templates/People"),
        ];

        Assert.All(answers, answer => Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), answer.Refusal));
        Assert.Equal(0L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Fact]
    public async Task NobodyWithoutTheRightGetsAFileRead()
    {
        const int MoreThanARequest = 4 * 1024 * 1024;
        var email = $"member@{organization.Slug}.test";
        await organization.AddMemberAsync(email, Role.Planner);
        var member = new ImportClient(await api.SignInAsync(organization, email), organization);
        await using var closed = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?> { ["Imports:Enabled"] = "false" },
        };
        var early = new ImportClient(await closed.SignInAsync(organization), organization);

        // Reading any of these bodies would give an error of its own.
        var cut = await member.SendCutAsync("Locations", Locations, 10);
        var large = await OrganizationClient.AnswerAsync(member.SendAsync("Locations", new byte[MoreThanARequest]));
        var switchedOff = await early.SendCutAsync("Locations", Locations, 10);

        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), cut.Refusal);
        Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), large.Refusal);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "import.closed"), switchedOff.Refusal);
    }

    [Theory]
    [InlineData("People", "\"email\",\"displayName\",\"facilityCode\",\"role\"")]
    [InlineData("Locations", "\"code\",\"name\",\"type\",\"parentCode\"")]
    public async Task ATemplateHasTheHeadersOnly(string kind, string header) =>
        Assert.Equal($"{header}\r\n", (await admin.ReadTextAsync($"templates/{kind}")).TrimStart('\uFEFF'));

    [Fact]
    public async Task TheTemplateOfAssetsHasTheAttributes()
    {
        await CategoryAsync(admin, "PUMP", "power");
        await CategoryAsync(admin, "FAN", "power", "airflow");

        var template = await admin.ReadTextAsync("templates/Assets");

        Assert.EndsWith(
            "\"warrantyEndsOn\",\"attribute.airflow\",\"attribute.power\"\r\n", template, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APersonMapsTheirOwnHeaders()
    {
        object[] mapping =
        [
            new { header = "Kennung", field = "code" }, new { header = "Bezeichnung", field = "name" },
            new { header = "Notiz", field = (string?)null },
        ];

        var preview = await admin.PreviewAsync(
            "Locations", "Kennung;Bezeichnung;type;Notiz\nA;One;Area;private", mapping: mapping);

        Assert.Equal((1, 0, 0), ImportClient.CountsOf(preview));
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM org.import_rows WHERE batch_id = $1 AND data::text LIKE '%private%'", preview.Id));
    }

    [Fact]
    public async Task TheLongestListOfErrorsIsCutAndSaysSo()
    {
        await using var host = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?> { ["Imports:MostReportedErrors"] = "3" },
        };
        var client = new ImportClient(await host.SignInAsync(organization), organization);

        var preview = await client.PreviewAsync(
            "Locations", Locations + string.Concat(Enumerable.Range(1, 5).Select(number => $"L{number},,Area,\n")));

        Assert.Equal(5, preview.Body.GetProperty("errorCount").GetInt32());
        Assert.Equal(3, ImportClient.IssuesOf(preview).Count());
        Assert.Equal(5, (await client.ReadTextAsync($"{preview.Id}/errors")).Split("\r\n").Length - 1);
        var page = await client.Records.GetAsync($"imports/{preview.Id}?page=2&pageSize=2");
        Assert.Equal([(3, "name", "required")], ImportClient.IssuesOf(page));
    }

    [Fact]
    public async Task TheLimitOfStoredErrorsCountsForAllRowsTogether()
    {
        await using var host = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?> { ["Imports:MostReportedErrors"] = "3" },
        };
        var client = new ImportClient(await host.SignInAsync(organization), organization);

        var preview = await client.PreviewAsync("Locations", $"{Locations},,Area,\n,,Area,\n,,Area,");

        Assert.Equal(6, preview.Body.GetProperty("errorCount").GetInt32());
        Assert.Equal(3, ImportClient.IssuesOf(preview).Count());
        Assert.Equal("2 3", await organization.ExecuteAsync(
            "SELECT concat_ws(' ', count(*), sum(jsonb_array_length(issues))) FROM org.import_rows WHERE batch_id = $1",
            preview.Id));
    }

    [Fact]
    public async Task ALongKeyOfAnAttributeIsRefusedAndNotRepeated()
    {
        var key = new string('k', 100_000);

        var refused = await admin.PreviewAsync(
            "Assets", $"code,name,locationCode,categoryCode,criticality,attribute.{key}\nP1,Pump,HQ,PUMP,Low,5");

        Assert.Equal((HttpStatusCode.BadRequest, "import.mapping"), refused.Refusal);
        Assert.Equal(["columns.6"], refused.Fields);
        Assert.DoesNotContain("kkk", refused.Body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EmptyColumnsOfASpreadsheetDoNotDisturb()
    {
        var empty = await admin.PreviewAsync("Locations", "code;name;type;;\nA;One;Area;;\nB;Two;Area;;");
        var filled = await admin.PreviewAsync("Locations", "code;name;type;;\nA;One;Area;;\nB;Two;Area;;x");

        Assert.Equal((HttpStatusCode.Created, (2, 0, 0)), (empty.Status, ImportClient.CountsOf(empty)));
        Assert.Equal((HttpStatusCode.BadRequest, "import.mapping"), filled.Refusal);
        Assert.Equal(["columns.5"], filled.Fields);
    }

    [Fact]
    public async Task ABadRequestSaysWhatIsWrong()
    {
        // The type of a form without the boundary between its parts.
        using var content = new StringContent("kind", Encoding.UTF8, "multipart/form-data");
        var noForm = await admin.Records.PostAsync("imports/preview", content);
        var kind = await admin.PreviewAsync("Everything", Locations + "A,One,Area,");
        var number = await admin.PreviewAsync("1", Locations + "A,One,Area,");
        var unknown = await admin.PreviewAsync("99", Locations + "A,One,Area,");
        var template = await admin.Records.GetAsync("imports/templates/99");
        var mapping = await admin.PreviewAsync("Locations", Locations + "A,One,Area,", mapping: "code");
        var language = await admin.PreviewAsync("Locations", Locations + "A,,Area,");
        var encoding = await OrganizationClient.AnswerAsync(admin.SendAsync("Locations", [(byte)'a', (byte)'\n', 0xE4]));

        Assert.Equal((HttpStatusCode.BadRequest, "import.file_invalid"), noForm.Refusal);
        Assert.Equal(["kind"], kind.Fields);
        Assert.Equal(["kind"], number.Fields);
        Assert.All((Answer[])[unknown, template], answer =>
        {
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), answer.Refusal);
            Assert.Equal(["kind"], answer.Fields);
        });
        Assert.Equal(["mapping"], mapping.Fields);
        Assert.Equal(["language"], (await admin.Records.GetAsync($"imports/{language.Id}/errors?language=xx")).Fields);
        Assert.Equal((HttpStatusCode.BadRequest, "import.encoding"), encoding.Refusal);
    }

    [Fact]
    public async Task TheSizeAndTheNumberOfFilesAreLimited()
    {
        const int LargestFile = 2 * 1024 * 1024;
        await using var host = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?> { ["Imports:FilesPerMinute"] = "3" },
        };
        var client = new ImportClient(await host.SignInAsync(organization), organization);
        (HttpStatusCode, string?) tooLarge = (HttpStatusCode.RequestEntityTooLarge, "import.file_too_large");

        var file = await OrganizationClient.AnswerAsync(client.SendAsync("Locations", new byte[LargestFile + 1]));
        var request = await OrganizationClient.AnswerAsync(client.SendAsync("Locations", new byte[LargestFile * 2]));
        var last = await client.PreviewAsync("Locations", Locations + "A,One,Area,");
        using var refused = await client.SendAsync("Locations", [1]);

        Assert.Equal((tooLarge, tooLarge), (file.Refusal, request.Refusal));
        Assert.Equal(HttpStatusCode.Created, last.Status);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("rate_limited", await BrowserClient.ReadCodeAsync(refused));
        Assert.Equal(TimeSpan.FromMinutes(1), refused.Headers.RetryAfter?.Delta);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(50)]
    [InlineData(300)]
    public async Task ACutFormIsABadRequest(int missingBytes)
    {
        var refused = await admin.SendCutAsync("Locations", Locations + "A,One,Area,", missingBytes);

        Assert.Equal((HttpStatusCode.BadRequest, "import.file_invalid"), refused.Refusal);
    }

    [Fact]
    public async Task ABodyThatIsTooLongIsRefusedWithoutItsLength()
    {
        using var form = new UnannouncedContent(admin.Form("Locations", new byte[4 * 1024 * 1024]));
        Assert.Null(form.Headers.ContentLength);

        var refused = await admin.Records.PostAsync("imports/preview", form);

        Assert.Equal((HttpStatusCode.RequestEntityTooLarge, "import.file_too_large"), refused.Refusal);
    }

    internal static async Task CategoryAsync(ImportClient client, string code, params string[] numbers)
    {
        ArgumentNullException.ThrowIfNull(client);
        var created = await client.Records.PostAsync("asset-categories", new { code, name = code });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var attributes = numbers.Select(key => new { key, group = "Physical", label = key, type = "Number", unit = "kW" });
        var changed = await client.Records.PutAsync(
            $"asset-categories/{created.Id}/attributes", new { version = created.Version, attributes });
        Assert.Equal(HttpStatusCode.OK, changed.Status);
    }
}
