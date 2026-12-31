using System.Net;
using System.Net.Http.Headers;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A person of one organization tries the identifiers and codes of another one.</summary>
public sealed class CrossingRequestTests(DatabaseFixture database, StorageFixture storage)
    : IClassFixture<StorageFixture>, IAsyncLifetime
{
    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) NoSuchJoin = (HttpStatusCode.NotFound, "join.not_found");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;

    private ApiHost api = null!;
    private TestOrganization owner = null!;
    private TestOrganization stranger = null!;
    private BrowserClient ownerBrowser = null!;
    private OrganizationClient ownerClient = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys) { Settings = storage.Settings };
        owner = await TestOrganization.CreateAsync(database);
        stranger = await TestOrganization.CreateAsync(database);
        ownerBrowser = await api.SignInAsync(owner);
        ownerClient = new OrganizationClient(ownerBrowser, owner);
    }

    public async ValueTask DisposeAsync()
    {
        ownerBrowser.Dispose();
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task FilesAndLabelsOfAnotherOrganizationDoNotExist(Role role)
    {
        var asset = await CreateAssetAsync();
        var file = await UploadAsync(ownerClient, asset);
        Assert.Equal(HttpStatusCode.Created, file.Status);
        await owner.PassFilesAsync();
        var label = await ownerClient.PostAsync($"assets/{asset}/labels", new { });
        Assert.Equal(HttpStatusCode.Created, label.Status);
        var code = label.Body.GetProperty("code").GetString()!;
        var site = owner.FacilityId;
        var siteLabel = await ownerClient.PostAsync($"locations/{site}/labels", new { });
        Assert.Equal(HttpStatusCode.Created, siteLabel.Status);
        var siteCode = siteLabel.Body.GetProperty("code").GetString()!;
        using var browser = await SignInStrangerAsync(role);

        // Once inside the own organization, and once with the address of the other one.
        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            Answer[] answers =
            [
                await client.GetAsync($"assets/{asset}"),
                await client.GetAsync($"assets/{asset}/files"),
                await client.GetAsync($"files/{file.Id}/content"),
                await client.GetAsync($"files/{file.Id}/thumbnail"),
                await client.DeleteAsync($"files/{file.Id}"),
                await UploadAsync(client, asset),
                await client.GetAsync($"assets/{asset}/labels/current"),
                await client.GetAsync($"assets/{asset}/labels/current/svg"),
                await client.PostAsync($"assets/{asset}/labels", new { }),
                await client.PostAsync($"labels/{label.Id}/revoke", new { }),
                await client.GetAsync($"locations/{site}/files"),
                await client.GetAsync($"locations/{site}/work"),
                await client.GetAsync($"locations/{site}/history"),
                await client.GetAsync($"assets?locationId={site}"),
                await client.GetAsync($"locations/{site}/labels/current"),
                await client.GetAsync($"locations/{site}/labels/current/svg"),
                await client.PostAsync($"locations/{site}/labels", new { }),
                await client.PostAsync($"labels/{siteLabel.Id}/revoke", new { }),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        Assert.Equal(NotFound, (await ResolveAsync(browser, code)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ResolveAsync(ownerBrowser, code)).Status);
        Assert.Equal(NotFound, (await ResolveTargetAsync(browser, siteCode)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ResolveTargetAsync(ownerBrowser, siteCode)).Status);
        using var content = await ownerBrowser.GetAsync($"/api/v1/orgs/{owner.Id}/files/{file.Id}/content");
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Requester)]
    public async Task NobodyDecidesAboutTheNewMembersOfAnotherOrganization(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var present = await FirstAsync(owner, "identity.join_links");
        var request = (Guid)(await owner.ExecuteAsync(
            "UPDATE identity.join_requests SET status = 'Pending' WHERE tenant_id = $1 RETURNING id", owner.Id))!;
        using var browser = await SignInStrangerAsync(role);

        // In the own organization the record is missing, in the other one the organization itself.
        foreach (var (address, missing) in new[] { (stranger, NoSuchJoin), (owner, NotFound) })
        {
            var client = new OrganizationClient(browser, address);
            Answer[] answers =
            [
                await client.PostAsync($"join-links/{present}/revoke", new { version = 1 }),
                await client.PostAsync($"join-requests/{request}/approve", new { version = 1 }),
                await client.PostAsync($"join-requests/{request}/reject", new { version = 1 }),
            ];

            Assert.All(answers, answer => AssertRefused(role, answer, missing));
        }

        // The site in a body is a wrong value and not a wrong address. Only somebody for all sites gets as far as that.
        var link = new { facilityId = owner.FacilityId, role = nameof(Role.Requester), validDays = 7, maxUses = 1 };
        Assert.Equal(
            role == Role.OrgAdmin ? (HttpStatusCode.BadRequest, "validation.failed") : Forbidden,
            (await new OrganizationClient(browser, stranger).PostAsync("join-links", link)).Refusal);
        Assert.Equal(NotFound, (await new OrganizationClient(browser, owner).PostAsync("join-links", link)).Refusal);

        Assert.Equal(1L, await owner.ExecuteAsync(
            "SELECT count(*) FROM identity.join_requests WHERE tenant_id = $1 AND status = 'Pending'", owner.Id));
        Assert.Equal(1L, await owner.ExecuteAsync(
            "SELECT count(*) FROM identity.join_links WHERE tenant_id = $1 AND version = 1", owner.Id));
        Assert.Equal(0L, await stranger.ExecuteAsync(
            "SELECT count(*) FROM identity.join_links WHERE tenant_id = $1", stranger.Id));
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task WorkAndRequestsOfAnotherOrganizationDoNotExist(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var work = await FirstAsync(owner, "org.work_orders");
        var type = await FirstAsync(owner, "org.work_types");
        var category = await FirstAsync(owner, "org.request_categories");
        var request = (await ownerClient.PostAsync(
            "requests",
            new { facilityId = owner.FacilityId, categoryId = category, title = "Leak", description = "Water." })).Id;
        var step = await FirstAsync(owner, "org.request_approval_steps");
        var before = await StateAsync();
        using var browser = await SignInStrangerAsync(role);

        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            var decision = new { version = 1, reason = "Not needed." };
            Answer[] answers =
            [
                await client.GetAsync($"requests/mine/{request}"),
                await client.PostAsync($"requests/mine/{request}/cancel", new { version = 1 }),
                await client.PostAsync(
                    $"work-orders/{request}/approve",
                    new { version = 1, workTypeId = type, priority = "Low", assignment = new { } }),
                await client.PostAsync($"work-orders/{request}/reject", decision),
                await client.GetAsync($"work-orders/{request}/approvers"),
                await client.PostAsync($"work-orders/{request}/approval-steps/{step}/approve", decision),
                await client.PostAsync($"work-orders/{request}/approval-steps/{step}/reject", decision),
                await client.PostAsync(
                    $"work-orders/{request}/approval-steps/{step}/pass-on",
                    new { version = 1, reason = "Away.", approverId = Guid.NewGuid() }),
                await client.GetAsync($"work-orders/{work}"),
                await client.GetAsync($"work-orders/{work}/history"),
                await client.GetAsync($"work-orders/{work}/time-entries"),
                await client.GetAsync($"work-orders/{work}/files"),
                await client.PutAsync(
                    $"work-orders/{work}",
                    new { version = 1, workTypeId = type, priority = "Low", title = "N", description = "N" }),
                await client.PutAsync($"work-orders/{work}/assignment", new { version = 1 }),
                await client.PostAsync($"work-orders/{work}/claim", new { version = 1 }),
                await client.PostAsync($"work-orders/{work}/view", new { version = 1 }),
                await client.PostAsync($"work-orders/{work}/start", new { version = 1 }),
                await client.PostAsync($"work-orders/{work}/hold", new { version = 1, reason = "Parts" }),
                await client.PostAsync($"work-orders/{work}/resume", new { version = 1 }),
                await client.PostAsync($"work-orders/{work}/submit", new { version = 1, solution = "Done." }),
                await client.PostAsync(
                    $"work-orders/{work}/postpone", new { version = 1, until = api.Clock.GetUtcNow().AddDays(2) }),
                await client.PostAsync($"work-orders/{work}/escalate", decision),
                await client.PostAsync($"work-orders/{work}/close", new { version = 1 }),
                await client.PostAsync($"work-orders/{work}/return", decision),
                await client.PostAsync($"work-orders/{work}/reopen", decision),
                await client.PostAsync($"work-orders/{work}/cancel", decision),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        if (role == Role.OrgAdmin)
        {
            var many = await new OrganizationClient(browser, stranger).PostAsync(
                "work-orders/bulk/cancel", new { items = new[] { new { id = work, version = 1 } }, reason = "Not needed." });
            Assert.Equal("not_found", Assert.Single(many.Body.EnumerateArray()).GetProperty("code").GetString());
        }

        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task ServiceLevelsAndEscalationsOfAnotherOrganizationDoNotExist(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var calendar = await FirstAsync(owner, "org.work_calendars");
        var policy = await FirstAsync(owner, "org.sla_policies");
        var rules = await FirstAsync(owner, "org.escalation_rule_sets");
        var before = await StateAsync();
        using var browser = await SignInStrangerAsync(role);

        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            Answer[] answers =
            [
                await client.PutAsync($"sla/calendars/{calendar}", Calendar(null)),
                await client.PostAsync($"sla/calendars/{calendar}/publish", new { version = 1 }),
                await client.DeleteAsync($"sla/calendars/{calendar}?version=1"),
                await client.PutAsync($"sla/policies/{policy}", Policy(null, calendar)),
                await client.PostAsync($"sla/policies/{policy}/publish", new { version = 1 }),
                await client.DeleteAsync($"sla/policies/{policy}?version=1"),
                await client.PutAsync($"escalation-rule-sets/{rules}", Rules(null)),
                await client.DeleteAsync($"escalation-rule-sets/{rules}?version=1"),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task ProceduresOfAnotherOrganizationDoNotExist(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var path = $"procedures/{await FirstAsync(owner, "org.procedures")}";
        var before = await StateAsync();
        using var browser = await SignInStrangerAsync(role);

        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            var definition = new { sections = Array.Empty<object>() };
            var preview = new { answers = Array.Empty<object>() };
            Answer[] answers =
            [
                await client.GetAsync(path),
                await client.PutAsync(path, new { version = 1, code = "N", title = "N" }),
                await client.GetAsync($"{path}/draft"),
                await client.PutAsync($"{path}/draft", new { version = 1, definition }),
                await client.PostAsync($"{path}/draft/preview", preview),
                await client.PostAsync($"{path}/publish", new { version = 1 }),
                await client.PostAsync($"{path}/copy", new { code = "N", title = "N" }),
                await client.PostAsync($"{path}/copy", new { code = "N", title = "N", number = 1 }),
                await client.PostAsync($"{path}/archive", new { version = 1 }),
                await client.PostAsync($"{path}/activate", new { version = 1 }),
                await client.GetAsync($"{path}/versions"),
                await client.GetAsync($"{path}/versions/1"),
                await client.PostAsync($"{path}/versions/1/preview", preview),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task FindingsRecordsAndDependentWorkOfAnotherOrganizationDoNotExist(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var finding = $"findings/{await FirstAsync(owner, "org.findings")}";
        var work = await FirstAsync(owner, "org.work_orders");
        var member = await FirstAsync(owner, "identity.memberships");
        var type = await FirstAsync(owner, "org.work_types");
        var inspection = await FirstAsync(owner, "org.inspections");
        var link = await FirstAsync(owner, "org.result_links");
        var hold = await FirstAsync(owner, "org.quality_holds");
        var document = $"compliance-documents/{await FirstAsync(owner, "org.compliance_documents")}";
        var before = await StateAsync();
        using var browser = await SignInStrangerAsync(role);

        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            Answer[] answers =
            [
                await client.GetAsync(document),
                await client.GetAsync($"compliance-documents?inspectionId={inspection}"),
                await client.GetAsync($"compliance-documents?workOrderId={work}"),
                await client.PostAsync($"{document}/retry", new { }),
                await client.GetAsync(finding),
                await client.GetAsync($"{finding}/history"),
                await client.PostAsync(
                    $"{finding}/assign",
                    new { version = 1, severity = "Low", responsibleId = member, dueAt = api.Clock.GetUtcNow().AddDays(2) }),
                await client.PostAsync($"{finding}/correct", new { version = 1, rootCause = "N", correction = "N" }),
                await client.PostAsync($"{finding}/create-order", new { }),
                await client.PostAsync($"{finding}/verify", new { version = 1, passed = true, reason = "N" }),
                await client.PostAsync($"{finding}/reopen", new { version = 1, reason = "N" }),
                await client.GetAsync($"inspections/{inspection}/result"),
                await client.GetAsync($"inspections/{inspection}/result-links"),
                await client.PostAsync(
                    $"inspections/{inspection}/result-links",
                    new { recipientName = "N", recipientEmail = "n@example.test", validDays = 7 }),
                await client.GetAsync($"result-links/{link}/openings"),
                await client.PostAsync($"result-links/{link}/revoke", new { version = 1 }),
                await client.GetAsync($"quality-holds/{hold}"),
                await client.PostAsync($"quality-holds/{hold}/confirm-isolation", new { place = "N" }),
                await client.PostAsync($"quality-holds/{hold}/decide", new { outcome = "Released", reason = "N" }),
                await client.GetAsync($"work-orders/{work}/materials"),
                await client.PutAsync($"inspections/{inspection}/reviews/{Guid.NewGuid()}", new { documentId = Guid.NewGuid() }),
                await client.GetAsync($"work-orders/{work}/dependents"),
                await client.PostAsync(
                    $"work-orders/{work}/dependents",
                    new
                    {
                        version = 1, title = "N", workTypeId = type, priority = "Low", diagnosis = "N", reason = "N",
                        isRequired = true, assignment = new { assigneeId = member },
                    }),
                await client.PostAsync(
                    $"work-orders/{work}/dependents/link",
                    new { version = 1, workOrderId = work, diagnosis = "N", reason = "N", isRequired = true }),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        Assert.Equal(before, await StateAsync());
    }

    /// <summary>The ready forms are the same for everybody, but the way to them leads through the own organization.</summary>
    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.Planner)]
    public async Task NobodyReachesTheGalleryThroughAnotherOrganization(Role role)
    {
        const string Path = "procedure-gallery/lift-visual-check";
        var before = await StateAsync();
        using var browser = await SignInStrangerAsync(role);
        var client = new OrganizationClient(browser, owner);

        Answer[] answers =
        [
            await client.GetAsync("procedure-gallery"),
            await client.GetAsync(Path),
            await client.PostAsync($"{Path}/preview", new { answers = Array.Empty<object>() }),
            await client.PostAsync($"{Path}/copy", new { code = "N", version = 1 }),
        ];

        Assert.All(answers, answer => AssertRefused(role, answer));
        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task TheProcedureOfWorkOfAnotherOrganizationDoesNotExist(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var template = await FirstAsync(owner, "org.work_order_templates");
        var work = $"work-orders/{await FirstAsync(owner, "org.work_orders")}";
        var type = await FirstAsync(owner, "org.work_types");
        var before = await StateAsync();
        using var browser = await SignInStrangerAsync(role);

        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            Answer[] answers =
            [
                await client.GetAsync($"{work}/procedure"),
                await client.PutAsync($"{work}/procedure", new { version = 1 }),
                await client.GetAsync($"{work}/template-difference?templateId={template}"),
                await client.PostAsync(
                    $"{work}/template", new { version = 1, templateId = template, templateVersion = 1, isConfirmed = true }),
                await client.GetAsync($"work-order-templates/{template}"),
                await client.PutAsync(
                    $"work-order-templates/{template}",
                    new { version = 1, name = "N", title = "N", description = "N", workTypeId = type, priority = "Low" }),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData(Role.OrgAdmin)]
    [InlineData(Role.StoreKeeper)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task BudgetsAndStockOfAnotherOrganizationDoNotExist(Role role)
    {
        await IsolationSeed.FillAsync(owner);
        var budget = await FirstAsync(owner, "org.annual_budgets");
        var source = await FirstAsync(owner, "org.stock_sources");
        var part = await FirstAsync(owner, "org.parts");
        var before = await StateAsync();
        using var browser = await SignInStrangerAsync(role);

        foreach (var client in new[] { new OrganizationClient(browser, stranger), new OrganizationClient(browser, owner) })
        {
            Answer[] answers =
            [
                await client.GetAsync($"annual-budgets/{budget}/versions/1"),
                await client.GetAsync($"annual-budgets/{budget}/figures"),
                await client.GetAsync($"annual-budgets/{budget}/commitments"),
                await client.PutAsync(
                    $"annual-budgets/{budget}/draft",
                    new
                    {
                        lines = new[] { new { facilityId = stranger.FacilityId, kind = "Part", amount = 1 } },
                        version = 1,
                    }),
                await client.PostAsync($"annual-budgets/{budget}/approve", new { version = 1 }),
                await client.GetAsync($"parts/{part}/supply"),
                await client.DeleteAsync($"stock-sources/{source}"),
                await client.PostAsync(
                    $"stock-sources/{source}/reconciliations",
                    new
                    {
                        source = "S",
                        bins = new[] { new { partId = part, binId = Guid.NewGuid(), quantity = 1 } },
                        version = 1,
                    }),
            ];
            Assert.All(answers, answer => AssertRefused(role, answer));
        }

        Assert.Equal(before, await StateAsync());
    }

    [Theory]
    [InlineData("work-orders")]
    [InlineData("approvals")]
    [InlineData("requests/mine")]
    [InlineData("work-order-templates")]
    [InlineData("procedures")]
    [InlineData("request-categories")]
    [InlineData("closure-codes")]
    [InlineData("sla/calendars")]
    [InlineData("sla/policies")]
    [InlineData("escalation-rule-sets")]
    [InlineData("findings")]
    [InlineData("annual-budgets")]
    [InlineData("stock-sources")]
    public async Task AListEndsAtTheOrganization(string path)
    {
        await IsolationSeed.FillAsync(owner);
        await ownerClient.PostAsync("requests", new
        {
            facilityId = owner.FacilityId,
            categoryId = await FirstAsync(owner, "org.request_categories"),
            title = "Leak",
            description = "Water.",
        });
        using var browser = await api.SignInAsync(stranger);

        Assert.NotEmpty((await ownerClient.ReadAsync(path)).GetProperty("items").EnumerateArray());
        Assert.Empty(
            (await new OrganizationClient(browser, stranger).ReadAsync(path)).GetProperty("items").EnumerateArray());
    }

    /// <summary>The administrator has every right in the own organization, and there names a record of the other one.</summary>
    [Fact]
    public async Task NoNewRecordNamesOneOfAnotherOrganization()
    {
        await IsolationSeed.FillAsync(owner);
        using var browser = await api.SignInAsync(stranger);
        var client = new OrganizationClient(browser, stranger);
        var category = await client.PostAsync("request-categories", new { name = "Water", priority = "Low" });
        Assert.Equal(HttpStatusCode.Created, category.Status);
        var work = new Dictionary<string, object?>
        {
            ["facilityId"] = stranger.FacilityId,
            ["workTypeId"] = await FirstAsync(stranger, "org.work_types"),
            ["categoryId"] = category.Id,
            ["priority"] = "Low",
            ["title"] = "Leak",
            ["description"] = "Water.",
        };
        var own = await client.PostAsync("work-orders", work);
        Assert.Equal(HttpStatusCode.Created, own.Status);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync("requests", work)).Status);

        var site = owner.FacilityId;
        var (location, asset) = (await FirstAsync(owner, "org.locations"), await FirstAsync(owner, "org.assets"));
        var type = await FirstAsync(owner, "org.work_types");
        var (group, team) = (await FirstAsync(owner, "org.request_categories"), await FirstAsync(owner, "org.teams"));
        var department = await FirstAsync(owner, "org.departments");
        var member = await FirstAsync(owner, "identity.memberships");
        var calendar = await FirstAsync(owner, "org.work_calendars");
        foreach (var (field, id) in new[]
        {
            ("facilityId", site), ("locationId", location), ("assetId", asset), ("categoryId", group), ("workTypeId", type),
        })
        {
            var wrong = new Dictionary<string, object?>(work) { [field] = id };
            AssertWrongTarget(field, await client.PostAsync("work-orders", wrong));
            if (field != "workTypeId")
            {
                AssertWrongTarget(field, await client.PostAsync("requests", wrong));
            }

            if (field != "facilityId")
            {
                wrong["version"] = own.Version;
                AssertWrongTarget(field, await client.PutAsync($"work-orders/{own.Id}", wrong));
            }
        }

        foreach (var (field, id) in new[] { ("assigneeId", member), ("teamId", team), ("departmentId", department) })
        {
            var assignment = new Dictionary<string, object?> { [field] = id };
            AssertWrongTarget(field, await client.PostAsync(
                "work-orders", new Dictionary<string, object?>(work) { ["assignment"] = assignment }));
            assignment["version"] = own.Version;
            AssertWrongTarget(field, await client.PutAsync($"work-orders/{own.Id}/assignment", assignment));
        }

        await AssertNoForeignClosureCodeAsync(client, work);
        AssertWrongTarget("workTypeId", await client.PostAsync(
            "work-order-templates",
            new { name = "N", title = "N", description = "N", workTypeId = type, priority = "Low" }));
        await AssertNoForeignProcedureAsync(client, own, work);
        var kind = await FirstAsync(owner, "org.asset_categories");
        Assert.Equal(["assetCategoryId"], (await client.PostAsync(
            "procedures", new { code = "N", title = "N", assetCategoryId = kind })).Fields);
        Assert.Equal(["workTypeId"], (await client.PostAsync(
            "procedures", new { code = "N", title = "N", workTypeId = type })).Fields);
        AssertWrongTarget("facilityId", await client.PostAsync("sla/policies", Policy(site, calendar)));
        AssertWrongTarget("calendarSeriesId", await client.PostAsync("sla/policies", Policy(null, calendar)));
        AssertWrongTarget("facilityId", await client.PostAsync("escalation-rule-sets", Rules(site)));
        var series = (Guid)(await owner.ExecuteAsync(
            "SELECT series_id FROM org.work_calendars WHERE tenant_id = $1", owner.Id))!;
        Assert.Equal(NotFound, (await client.PostAsync("sla/calendars", Calendar(series))).Refusal);
    }

    /// <summary>An asset can move to another site later. The work keeps its own site and is still done to its end.</summary>
    [Fact]
    public async Task WorkIsStillDoneAfterItsAssetHasMoved()
    {
        await IsolationSeed.FillAsync(owner);
        var asset = await FirstAsync(owner, "org.assets");
        var assignee = await ownerClient.AddMemberAsync("moves", Role.Technician);
        var created = await ownerClient.PostAsync("work-orders", new
        {
            facilityId = owner.FacilityId,
            workTypeId = await FirstAsync(owner, "org.work_types"),
            assetId = asset,
            priority = "Low",
            title = "Leak",
            description = "Water.",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        await owner.ExecuteAsync(
            """
            WITH site AS (INSERT INTO org.facilities (tenant_id, id, code, name, time_zone, created_at, version)
                VALUES ($1, gen_random_uuid(), 'MOVED', 'Moved', 'UTC', now(), 1) RETURNING id)
            UPDATE org.assets SET facility_id = (SELECT id FROM site) WHERE id = $2
            """,
            owner.Id, asset);

        var assigned = await ownerClient.PutAsync(
            $"work-orders/{created.Id}/assignment", new { version = created.Version, assigneeId = assignee });
        Assert.Equal(HttpStatusCode.OK, assigned.Status);
        using var browser = await api.SignInAsync(owner, $"moves@{owner.Slug}.test");
        var technician = new OrganizationClient(browser, owner);
        var started = await technician.PostAsync($"work-orders/{created.Id}/start", new { version = assigned.Version });
        Assert.Equal(HttpStatusCode.OK, started.Status);
        Assert.Equal(HttpStatusCode.OK, (await technician.PostAsync(
            $"work-orders/{created.Id}/submit", new { version = started.Version, solution = "Done." })).Status);
        Assert.Equal(asset, (Guid)(await owner.ExecuteAsync(
            "SELECT asset_id FROM org.work_orders WHERE id = $1", created.Id))!);
    }

    [Fact]
    public async Task ThePasswordOpensOnlyTheOwnOrganization()
    {
        using var browser = api.CreateBrowser();

        using var crossing = await browser.SignInAsync(stranger.Slug, owner.AdminEmail, TestOrganization.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, crossing.StatusCode);
        Assert.Equal("auth.invalid_credentials", await BrowserClient.ReadCodeAsync(crossing));
        Assert.Equal(0L, await stranger.ExecuteAsync(
            "SELECT count(*) FROM identity.sessions WHERE tenant_id = $1", stranger.Id));

        using var right = await browser.SignInAsync(owner.Slug, owner.AdminEmail, TestOrganization.Password);
        Assert.True(right.IsSuccessStatusCode);
        using var switching = await browser.PostAsync("/api/v1/auth/organization", new { organizationId = stranger.Id });
        Assert.Equal(HttpStatusCode.NotFound, switching.StatusCode);
    }

    /// <summary>A role without the right hears that. Whoever has the right hears that the record does not exist.</summary>
    private static void AssertRefused(Role role, Answer answer, (HttpStatusCode, string?)? missing = null)
    {
        var absent = missing ?? NotFound;
        if (role == Role.OrgAdmin)
        {
            Assert.Equal(absent, answer.Refusal);
        }
        else
        {
            Assert.Contains(answer.Refusal, new[] { absent, Forbidden });
        }
    }

    /// <summary>The code comes with the delivery, so the work needs somebody who has started it.</summary>
    private async Task AssertNoForeignClosureCodeAsync(OrganizationClient client, Dictionary<string, object?> work)
    {
        var assignee = await client.AddMemberAsync("delivers", Role.Technician);
        var assigned = await client.PostAsync("work-orders", new Dictionary<string, object?>(work)
        {
            ["assignment"] = new { assigneeId = assignee },
        });
        Assert.Equal(HttpStatusCode.Created, assigned.Status);
        using var browser = await api.SignInAsync(stranger, $"delivers@{stranger.Slug}.test");
        var technician = new OrganizationClient(browser, stranger);
        var started = await technician.PostAsync($"work-orders/{assigned.Id}/start", new { version = assigned.Version });
        Assert.Equal(HttpStatusCode.OK, started.Status);

        AssertWrongTarget("closureCodeId", await technician.PostAsync($"work-orders/{assigned.Id}/submit", new
        {
            version = started.Version,
            solution = "Done.",
            closureCodeId = await FirstAsync(owner, "org.closure_codes"),
        }));
    }

    /// <summary>A template and work of the own organization name a department, a procedure or a template of the other one.</summary>
    private async Task AssertNoForeignProcedureAsync(OrganizationClient client, Answer own, Dictionary<string, object?> work)
    {
        var template = await FirstAsync(owner, "org.work_order_templates");
        var choice = new { procedureId = await FirstAsync(owner, "org.procedures") };
        var form = new Dictionary<string, object?>
        {
            ["name"] = "N",
            ["title"] = "N",
            ["description"] = "N",
            ["workTypeId"] = work["workTypeId"],
            ["priority"] = "Low",
        };
        foreach (var (field, value) in new (string, object)[]
        {
            ("departmentId", await FirstAsync(owner, "org.departments")),
            ("procedureId", choice.procedureId),
        })
        {
            AssertWrongTarget(field, await client.PostAsync(
                "work-order-templates", new Dictionary<string, object?>(form) { [field] = value }));
        }

        // The procedure and its field are its own, so only the template behind the link is foreign.
        var (procedure, question) = await PublishAsync(client);
        var target = await client.PostAsync("work-order-templates", form);
        Assert.Equal(HttpStatusCode.Created, target.Status);
        AssertWrongTarget("followUps", await LinkAsync("Foreign", template));
        Assert.Equal(HttpStatusCode.Created, (await LinkAsync("Own", target.Id)).Status);

        AssertWrongTarget("templateId", await client.PostAsync(
            "work-orders", new Dictionary<string, object?>(work) { ["templateId"] = template }));
        AssertWrongTarget("procedure", await client.PostAsync(
            "work-orders", new Dictionary<string, object?>(work) { ["procedure"] = choice }));
        AssertWrongTarget("procedure", await client.PutAsync(
            $"work-orders/{own.Id}/procedure", new { version = own.Version, procedure = choice }));
        AssertWrongTarget("templateId", await client.GetAsync(
            $"work-orders/{own.Id}/template-difference?templateId={template}"));
        AssertWrongTarget("templateId", await client.PostAsync(
            $"work-orders/{own.Id}/template",
            new { version = own.Version, templateId = template, templateVersion = 1, isConfirmed = true }));

        Task<Answer> LinkAsync(string name, Guid templateId) => client.PostAsync(
            "work-order-templates", new Dictionary<string, object?>(form)
            {
                ["name"] = name,
                ["procedureId"] = procedure,
                ["followUps"] = new[] { new { fieldId = question, templateId } },
            });
    }

    /// <summary>A published procedure of the organization of this person, and its only field.</summary>
    private static async Task<(Guid Procedure, Guid Field)> PublishAsync(OrganizationClient client)
    {
        var field = Guid.NewGuid();
        var created = await client.PostAsync("procedures", new { code = "OWN-1", title = "Check the pump" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var saved = await client.PutAsync($"procedures/{created.Id}/draft", new
        {
            version = created.Version,
            definition = new
            {
                sections = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        title = "Pump",
                        fields = new[] { new { type = "yesNo", id = field, phase = "Work", label = "Is it dry?" } },
                    },
                },
            },
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await client.PostAsync($"procedures/{created.Id}/publish", new { version = saved.Version });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
        return (created.Id, field);
    }

    private static void AssertWrongTarget(string field, Answer answer)
    {
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.wrong_target"), answer.Refusal);
        Assert.Equal([field], answer.Fields);
    }

    private static object Calendar(Guid? series) => new
    {
        version = 1,
        seriesId = series,
        name = "N",
        timeZone = "UTC",
        hours = new[] { new { day = "Monday", fromMinute = 480, toMinute = 1020 } },
        holidays = Array.Empty<string>(),
    };

    private static object Policy(Guid? site, Guid calendar) => new
    {
        version = 1,
        facilityId = site,
        calendarSeriesId = calendar,
        targets = new[] { new { priority = "Low", responseMinutes = 60, resolutionMinutes = 120 } },
        pausingReasons = new[] { "Parts" },
    };

    private static object Rules(Guid? site) => new
    {
        version = 1,
        facilityId = site,
        levels = new[] { new { percent = 50, recipients = new[] { "Planner" } } },
    };

    private static async Task<Guid> FirstAsync(TestOrganization organization, string table) =>
        (Guid)(await organization.ExecuteAsync(
            $"SELECT id FROM {table} WHERE tenant_id = $1 ORDER BY id LIMIT 1", organization.Id))!;

    /// <summary>All work, service levels, escalations, procedures and findings of the owner as one text.</summary>
    private async Task<object?> StateAsync() => await owner.ExecuteAsync(
        """
        SELECT string_agg(line, ' ' ORDER BY line) FROM (
            SELECT w::text AS line FROM org.work_orders w WHERE tenant_id = $1
            UNION ALL SELECT c::text FROM org.work_calendars c WHERE tenant_id = $1
            UNION ALL SELECT p::text FROM org.sla_policies p WHERE tenant_id = $1
            UNION ALL SELECT s::text FROM org.sla_periods s WHERE tenant_id = $1
            UNION ALL SELECT r::text FROM org.escalation_rule_sets r WHERE tenant_id = $1
            UNION ALL SELECT e::text FROM org.escalations e WHERE tenant_id = $1
            UNION ALL SELECT t::text FROM org.work_order_templates t WHERE tenant_id = $1
            UNION ALL SELECT l::text FROM org.work_order_template_follow_ups l WHERE tenant_id = $1
            UNION ALL SELECT d::text FROM org.procedures d WHERE tenant_id = $1
            UNION ALL SELECT v::text FROM org.procedure_versions v WHERE tenant_id = $1
            UNION ALL SELECT l::text FROM org.result_links l WHERE tenant_id = $1
            UNION ALL SELECT h::text FROM org.quality_holds h WHERE tenant_id = $1
            UNION ALL SELECT f::text FROM org.findings f WHERE tenant_id = $1
            UNION ALL SELECT n::text FROM org.finding_corrections n WHERE tenant_id = $1
            UNION ALL SELECT o::text FROM org.finding_verifications o WHERE tenant_id = $1
            UNION ALL SELECT x::text FROM org.work_order_dependencies x WHERE tenant_id = $1
            UNION ALL SELECT y::text FROM org.compliance_documents y WHERE tenant_id = $1
            UNION ALL SELECT b::text FROM org.annual_budgets b WHERE tenant_id = $1
            UNION ALL SELECT i::text FROM org.annual_budget_versions i WHERE tenant_id = $1
            UNION ALL SELECT j::text FROM org.annual_budget_lines j WHERE tenant_id = $1
            UNION ALL SELECT k::text FROM org.stock_sources k WHERE tenant_id = $1) state
        """,
        owner.Id);

    private async Task<BrowserClient> SignInStrangerAsync(Role role)
    {
        var email = $"crossing@{stranger.Slug}.test";
        await stranger.AddMemberAsync(email, role);
        return await api.SignInAsync(stranger, email);
    }

    private async Task<Guid> CreateAssetAsync()
    {
        var category = await ownerClient.PostAsync("asset-categories", new { code = "PUMP", name = "Pump" });
        var asset = await ownerClient.PostAsync(
            "assets",
            new { code = "P-1", name = "P-1", categoryId = category.Id, facilityId = owner.FacilityId, criticality = "Low" });
        Assert.Equal(HttpStatusCode.Created, asset.Status);
        return asset.Id;
    }

    private static Task<Answer> UploadAsync(OrganizationClient client, Guid asset) => client.PostAsync(
        $"assets/{asset}/files?name=plate.jpg",
        new ByteArrayContent(TestImages.Photo()) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } });

    private static Task<Answer> ResolveAsync(BrowserClient browser, string code) =>
        OrganizationClient.AnswerAsync(browser.GetAsync($"/api/v1/labels/{Uri.EscapeDataString(code)}"));

    private static Task<Answer> ResolveTargetAsync(BrowserClient browser, string code) =>
        OrganizationClient.AnswerAsync(browser.GetAsync($"/api/v1/labels/{Uri.EscapeDataString(code)}/target"));
}
