using System.Diagnostics;
using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class ImportApplyTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string Locations = "code,name,type,parentCode\n";
    private const string Assets = "code,name,locationCode,categoryCode,criticality\n";
    private const string LocationCount = "SELECT count(*) FROM org.locations WHERE tenant_id = $1";
    private static readonly (HttpStatusCode, string?) Outdated = (HttpStatusCode.Conflict, "import.outdated");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private BrowserClient browser = null!;
    private ImportClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        browser = await api.SignInAsync(organization);
        admin = new ImportClient(browser, organization);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task ARepeatGetsTheFirstResult()
    {
        const string File = Locations + "A,One,Building,\nB,Two,Area,A";
        var preview = await admin.PreviewAsync("Locations", File);
        var second = await admin.PreviewAsync("Locations", File);

        var first = await admin.ApplyAsync(preview);
        var again = await admin.ApplyAsync(preview);
        var other = await admin.ApplyAsync(second, "another-key");
        var later = await admin.PreviewAsync("Locations", File);

        Assert.Equal((HttpStatusCode.Created, "Applied"), (first.Status, ImportClient.StatusOf(first)));
        Assert.All((Answer[])[again, other, later], answer =>
        {
            Assert.Equal(HttpStatusCode.OK, answer.Status);
            Assert.Equal(first.Body.GetRawText(), answer.Body.GetRawText());
        });
        Assert.Equal(2L, await organization.ExecuteAsync(LocationCount, organization.Id));
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'import.applied'",
            organization.Id));
        Assert.Equal(2L, await organization.ExecuteAsync(
            """
            SELECT count(*) FROM org.import_rows r JOIN org.locations l ON l.id = r.created_id
            WHERE r.batch_id = $1 AND r.data::text = '[]'
            """, preview.Id));
    }

    [Fact]
    public async Task OtherColumnsOrAnotherSiteAreAnotherImport()
    {
        const string File = "code,name,type,other\nA,One,Building,";
        object[] mapping = [new { header = "other", field = (string?)null }];
        object[] withParent = [new { header = "other", field = "parentCode" }];
        var south = await admin.Records.AddFacilityAsync("SOUTH");
        var first = await admin.ApplyAsync(await admin.PreviewAsync("Locations", File, mapping: mapping));

        var otherColumns = await admin.PreviewAsync("Locations", File, mapping: withParent);
        var otherSite = await admin.PreviewAsync("Locations", File, south, mapping);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Created, (0, 0, 1)), (otherColumns.Status, ImportClient.CountsOf(otherColumns)));
        Assert.Equal((HttpStatusCode.Created, (1, 0, 0)), (otherSite.Status, ImportClient.CountsOf(otherSite)));
    }

    [Fact]
    public async Task ConfirmationsAtTheSameTimeGiveOneResult()
    {
        const string File = Locations + "A,One,Building,\nB,Two,Area,A";
        var one = await admin.PreviewAsync("Locations", File);
        var two = await admin.PreviewAsync("Locations", File);
        Task<Answer>[] requests;
        await using (await HeldOrganization.HoldAsync(database, organization))
        {
            requests = [admin.ApplyAsync(one), admin.ApplyAsync(one), admin.ApplyAsync(two)];
            await WaitForBlockedAsync(requests.Length);
        }

        var answers = await Task.WhenAll(requests);

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(2, answers.Count(answer => answer.Status == HttpStatusCode.OK));
        Assert.Single(answers.Select(answer => answer.Id).Distinct());
        Assert.Equal(2L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Fact]
    public async Task AKeyNamesTheResultAndRefusesAnotherRequest()
    {
        var preview = await admin.PreviewAsync("Locations", Locations + "A,One,Building,");
        var address = $"{admin.Address}/{preview.Id}";

        using var first = await browser.PostAsync($"{address}/apply", new { version = preview.Version }, "key-1");
        using var repeat = await browser.PostAsync($"{address}/apply", new { version = preview.Version }, "key-1");
        using var other = await browser.PostAsync($"{address}/apply", new { version = 9 }, "key-1");

        Assert.Equal((HttpStatusCode.Created, address), (first.StatusCode, first.Headers.Location?.OriginalString));
        Assert.Equal((HttpStatusCode.Conflict, address), (repeat.StatusCode, repeat.Headers.Location?.OriginalString));
        Assert.Equal("idempotency.replayed", await BrowserClient.ReadCodeAsync(repeat));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, other.StatusCode);
        Assert.Equal("idempotency.mismatch", await BrowserClient.ReadCodeAsync(other));
        Assert.Equal(1L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Fact]
    public async Task AKeyIsBusyDuringTheFirstRequest()
    {
        var preview = await admin.PreviewAsync("Locations", Locations + "A,One,Building,");
        Task<Answer>[] requests;
        await using (await HeldOrganization.HoldAsync(database, organization))
        {
            requests = [admin.ApplyAsync(preview, "key-1"), admin.ApplyAsync(preview, "key-1")];
            var waiting = await await Task.WhenAny(requests)
                .WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
            Assert.Equal((HttpStatusCode.Conflict, "idempotency.in_progress"), waiting.Refusal);
        }

        Assert.Contains(await Task.WhenAll(requests), answer => answer.Status == HttpStatusCode.Created);
    }

    [Fact]
    public async Task AnotherVersionIsRefused()
    {
        var preview = await admin.PreviewAsync("Locations", Locations + "A,One,Building,");

        var refused = await admin.Records.PostAsync(
            $"imports/{preview.Id}/apply", new { version = preview.Version + 1 });

        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), refused.Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Fact]
    public async Task WhoLosesTheRightAfterThePreviewCanNeitherApplyNorRead()
    {
        var second = $"second@{organization.Slug}.test";
        await organization.AddMemberAsync(second, Role.OrgAdmin);
        var person = new ImportClient(await api.SignInAsync(organization, second), organization);
        var preview = await person.PreviewAsync("Locations", Locations + "A,One,Building,");
        await using var held = await HeldOrganization.HoldAsync(database, organization);

        // The first check of the right has passed already when the roles end.
        var request = person.ApplyAsync(preview);
        await held.EndRolesAsync(second);

        Assert.Equal(Forbidden, (await request).Refusal);
        Assert.Equal(Forbidden, (await person.ApplyAsync(preview)).Refusal);
        Assert.Equal(Forbidden, (await person.Records.GetAsync($"imports/{preview.Id}")).Refusal);
        Assert.Equal(Forbidden, (await person.Records.GetAsync($"imports/{preview.Id}/errors")).Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Theory]
    [InlineData("UPDATE org.locations SET is_active = false, version = version + 1 WHERE tenant_id = $1")]
    [InlineData("UPDATE org.locations SET name = 'New', version = version + 1 WHERE tenant_id = $1")]
    [InlineData("DELETE FROM org.locations WHERE tenant_id = $1")]
    [InlineData("UPDATE org.facilities SET is_active = false, version = version + 1 WHERE tenant_id = $1")]
    public async Task AChangedParentNeedsAnotherPreview(string change)
    {
        await admin.ImportAsync("Locations", Locations + "B1,Building,Building,");
        var preview = await admin.PreviewAsync("Locations", Locations + "F1,Floor,Floor,B1\nR1,Room,Area,F1");
        await organization.ExecuteAsync(change, organization.Id);

        var refused = await admin.ApplyAsync(preview);

        Assert.Equal(Outdated, refused.Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync($"{LocationCount} AND code <> 'B1'", organization.Id));
    }

    [Fact]
    public async Task ACodeThatIsTakenMeanwhileNeedsAnotherPreview()
    {
        var preview = await admin.PreviewAsync("Locations", Locations + "A,One,Building,\nB,Two,Building,");
        var created = await admin.Records.PostAsync(
            "locations", new { kind = "Building", parentId = organization.FacilityId, code = "B", name = "Meanwhile" });

        var refused = await admin.ApplyAsync(preview);

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal(Outdated, refused.Refusal);
        Assert.Equal(1L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Theory]
    [InlineData("UPDATE org.asset_categories SET is_active = false, version = version + 1 WHERE tenant_id = $1")]
    [InlineData("UPDATE org.asset_attribute_definitions SET unit = 'W' WHERE tenant_id = $1")]
    public async Task AChangedCategoryNeedsAnotherPreview(string change)
    {
        await ImportTests.CategoryAsync(admin, "PUMP", "power");
        var preview = await admin.PreviewAsync("Assets", Assets + "P1,Pump,HQ,PUMP,Low");
        Assert.Equal("Ready", ImportClient.StatusOf(preview));
        await organization.ExecuteAsync(change, organization.Id);

        Assert.Equal(Outdated, (await admin.ApplyAsync(preview)).Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM org.assets WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task APreviewEndsAfterADayWithoutTheWorker()
    {
        var one = await admin.PreviewAsync("Locations", Locations + "A,One,Building,");
        var two = await admin.PreviewAsync("Locations", Locations + "B,Two,Building,");

        // The session of the person has ended long before.
        api.Clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));
        var later = new ImportClient(await api.SignInAsync(organization), organization);
        var inTime = await later.ApplyAsync(one);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var tooLate = await later.ApplyAsync(two);
        var repeat = await later.ApplyAsync(one);

        Assert.Equal(HttpStatusCode.Created, inTime.Status);
        Assert.Equal((HttpStatusCode.Conflict, "import.expired"), tooLate.Refusal);
        Assert.Equal(HttpStatusCode.OK, repeat.Status);
        Assert.Equal("Ready", await organization.ExecuteAsync(
            "SELECT status FROM org.import_batches WHERE id = $1", two.Id));
        Assert.Equal(1L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Fact]
    public async Task AnAssetThatExistsNeedsNothingButItsCode()
    {
        await ImportTests.CategoryAsync(admin, "PUMP", "power");
        await ImportTests.CategoryAsync(admin, "FAN", "airflow");
        await admin.ImportAsync("Locations", Locations + "B1,Building,Building,");
        await admin.ImportAsync("Assets", Assets + "P1,Pump,HQ,PUMP,Low");

        // The place and the category of the first row stand in no other row.
        var preview = await admin.PreviewAsync("Assets", Assets + "P1,Other,B1,FAN,High\nP2,Pump,HQ,PUMP,Low");
        var stored = await organization.ExecuteAsync(
            "SELECT string_agg(c.value, ' ') FROM org.import_rows r, jsonb_array_elements(r.data) e, "
            + "jsonb_each_text(e) c WHERE r.batch_id = $1 AND r.position = 1", preview.Id);
        var applied = await admin.ApplyAsync(preview);

        Assert.Equal((1, 0, 1), ImportClient.CountsOf(preview));
        Assert.Equal(["P1", "code"], $"{stored}".Split(' ').Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.Created, applied.Status);
    }

    [Fact]
    public async Task ALocationThatCannotBeAddedLeavesNothing()
    {
        var preview = await admin.PreviewAsync(
            "Locations", Locations + "A,One,Building,\nB,Two,Floor,A\nC,Three,Building,");
        var before = await CountRecordsAsync();
        await using var held = await HeldOrganization.HoldRecordAsync(
            database, organization,
            "INSERT INTO org.locations (id, tenant_id, facility_id, kind, code, name, is_active, created_at, version) "
            + "VALUES (gen_random_uuid(), $1, $2, 'Building', 'C', 'Meanwhile', true, now(), 1)",
            organization.Id, organization.FacilityId);

        // The check of the file has passed already when the other record becomes visible.
        var request = admin.ApplyAsync(preview);
        await held.CommitWhenBlockedAsync();

        Assert.Equal(Outdated, (await request).Refusal);
        await AssertNothingAddedAsync(before, preview, 3);
        Assert.Equal("Meanwhile", await organization.ExecuteAsync(
            "SELECT string_agg(name, ' ') FROM org.locations WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task APersonWhoCannotBeInvitedLeavesNothing()
    {
        var last = $"last@{organization.Slug}.test";
        var preview = await admin.PreviewAsync(
            "People", $"email,facilityCode,role\nfirst@{organization.Slug}.test,HQ,Planner\n{last},HQ,Planner");
        var before = await CountRecordsAsync();
        await using var held = await HeldOrganization.HoldRecordAsync(
            database, organization,
            "INSERT INTO identity.invitations (id, tenant_id, email, normalized_email, status, "
            + "invited_by_membership_id, created_at, expires_at, version) "
            + "SELECT gen_random_uuid(), $1, $2, upper($2), 'Pending', id, now(), now() + interval '7 days', 1 "
            + "FROM identity.memberships WHERE tenant_id = $1",
            organization.Id, last);

        var request = admin.ApplyAsync(preview);
        await held.CommitWhenBlockedAsync();

        Assert.Equal(Outdated, (await request).Refusal);
        await AssertNothingAddedAsync(before, preview, 2);
        Assert.Equal(last, await organization.ExecuteAsync(
            "SELECT string_agg(email, ' ') FROM identity.invitations WHERE tenant_id = $1", organization.Id));
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.invitation_grants WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task TheLargestFileOfAssetsIsAppliedInTime()
    {
        const int MostRows = 5000;
        const int Attributes = 5;
        string[] keysOfAttributes = [.. Enumerable.Range(1, Attributes).Select(number => $"value_{number}")];
        await ImportTests.CategoryAsync(admin, "PUMP", keysOfAttributes);
        var header = $"{Assets.TrimEnd()},{string.Join(',', keysOfAttributes.Select(key => $"attribute.{key}"))}\n";
        var preview = await admin.PreviewAsync(
            "Assets",
            header + string.Join('\n', Enumerable.Range(1, MostRows).Select(row => $"P{row},Pump,HQ,PUMP,Low,1,2,3,4,5")));
        Assert.Equal((MostRows, 0, 0), ImportClient.CountsOf(preview));

        var watch = Stopwatch.StartNew();
        var applied = await admin.ApplyAsync(preview);
        watch.Stop();

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{MostRows} assets with {Attributes} attributes each: applied in {watch.Elapsed.TotalSeconds:F1} s");
        Assert.Equal(HttpStatusCode.Created, applied.Status);
        Assert.True(watch.Elapsed < TimeSpan.FromMinutes(1), $"The import took {watch.Elapsed}.");
        Assert.Equal((long)MostRows * Attributes, await organization.ExecuteAsync(
            "SELECT count(*) FROM org.asset_attribute_values WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task NewImportsCanBeSwitchedOffAndOldOnesStayReadable()
    {
        var applied = await admin.ImportAsync("Locations", Locations + "A,One,Building,");
        var open = await admin.PreviewAsync("Locations", Locations + "B,Two,Building,");
        await using var closed = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?> { ["Imports:Enabled"] = "false" },
        };
        var client = new ImportClient(await closed.SignInAsync(organization), organization);
        (HttpStatusCode, string?) refusal = (HttpStatusCode.ServiceUnavailable, "import.closed");

        Assert.Equal(refusal, (await client.PreviewAsync("Locations", Locations + "C,Three,Area,")).Refusal);
        Assert.Equal(refusal, (await client.ApplyAsync(open)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await client.Records.GetAsync($"imports/{applied.Id}")).Status);
        Assert.Equal(1L, await organization.ExecuteAsync(LocationCount, organization.Id));
    }

    [Fact]
    public async Task TheNumberOfQueriesDoesNotGrowWithTheRows()
    {
        const int ManyRows = 60;
        const string Queries = "Microsoft.EntityFrameworkCore.Database.Command";
        await using var host = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?> { [$"Logging:LogLevel:{Queries}"] = "Information" },
        };
        using var logs = new LogRecorder();
        logs.Listen(host.Services);
        var client = new ImportClient(await host.SignInAsync(organization), organization);
        await ImportTests.CategoryAsync(client, "PUMP", "power");
        await client.ImportAsync("Locations", Locations + "B1,Building,Building,");

        foreach (var (kind, header, row) in new (string, string, Func<string, string>)[]
        {
            ("Locations", "code,name,type,parentCode", name => $"L{name},Room,Area,B1"),
            ("Assets", "code,name,locationCode,categoryCode,criticality,attribute.power",
                name => $"P{name},Pump,B1,PUMP,Low,5"),
            ("People", "email,facilityCode,role", name => $"p{name}@{organization.Slug}.test,HQ,Technician"),
        })
        {
            var few = await CountAsync(2, "few");
            var many = await CountAsync(ManyRows, "many");

            Assert.InRange(few, 1, int.MaxValue);
            Assert.True(many <= few, $"{kind}: {few} queries for 2 rows, {many} for {ManyRows}");

            async Task<int> CountAsync(int rows, string name)
            {
                var before = Count();
                await client.ImportAsync(
                    kind, $"{header}\n{string.Join('\n', Enumerable.Range(1, rows).Select(number => row(name + number)))}");
                return Count() - before;
            }
        }

        int Count() => logs.Lines.Count(line => line.StartsWith($"{Queries} Executed", StringComparison.Ordinal));
    }

    /// <summary>The records that an import adds together with the locations or the people.</summary>
    private Task<object?> CountRecordsAsync() => organization.ExecuteAsync(
        """
        SELECT concat_ws(' ', (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1),
            (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1))
        """, organization.Id);

    private async Task AssertNothingAddedAsync(object? before, Answer preview, int rows)
    {
        Assert.Equal(before, await CountRecordsAsync());
        Assert.Equal($"Ready {rows}", await organization.ExecuteAsync(
            """
            SELECT concat_ws(' ', b.status, count(*) FILTER (WHERE r.data::text <> '[]' AND r.created_id IS NULL))
            FROM org.import_batches b JOIN org.import_rows r ON r.batch_id = b.id WHERE b.id = $1 GROUP BY b.status
            """, preview.Id));
    }

    /// <summary>Waits until so many requests wait for the row of an organization.</summary>
    private async Task WaitForBlockedAsync(int count)
    {
        const string Blocked =
            "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE '%platform.tenants%' "
            + "AND datname = current_database()";
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if ((long)(await organization.ExecuteAsync(Blocked))! >= count)
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }

        Assert.Fail("The requests did not wait for the organization.");
    }
}
