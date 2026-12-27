using System.Net;
using System.Text.Json;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class RequestRoutingTests(DatabaseFixture database) : RoutingTestBase(database)
{
    private static readonly (HttpStatusCode, string) Contradiction =
        (HttpStatusCode.Conflict, "request_routing.contradiction");

    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task ADraftChangesAndAPublishedVersionDoesNot()
    {
        var team = await CreateTeamAsync();
        var empty = await Admin.ReadAsync("request-routing");
        await PublishRulesAsync(Rule(new { categoryId = Category }, team, name: "Before"));

        await SaveRulesAsync(Rule(new { categoryId = Category }, team, name: "After"));

        var draft = await Admin.ReadAsync("request-routing");
        var published = await Admin.ReadAsync("request-routing/versions/1");
        Assert.Equal(0, empty.GetProperty("version").GetInt32());
        Assert.Equal("After", TextOf(draft.GetProperty("rules")[0], "name"));
        Assert.Equal(1, draft.GetProperty("publishedNumber").GetInt32());
        Assert.Equal("Before", TextOf(published.GetProperty("rules")[0], "name"));
        Assert.Equal(NotFound, (await Admin.GetAsync("request-routing/versions/2")).Refusal);
        Assert.Single(ItemsOf(await Admin.ReadAsync("request-routing/versions")));
    }

    [Fact]
    public async Task ContradictingRulesAreNotPublished()
    {
        Guid[] teams = [await CreateTeamAsync(), await CreateTeamAsync()];
        Guid[] rules = [Guid.NewGuid(), Guid.NewGuid()];
        await SaveRulesAsync(
            Rule(new { categoryId = Category }, teams[0], id: rules[0]),
            Rule(new { categoryId = Category }, teams[1], id: rules[1]),
            Rule(new { }, teams[0]));

        var refused = await PublishAsync();
        await SaveRulesAsync(
            Rule(new { categoryId = Category }, teams[0], id: rules[0]),
            Rule(new { categoryId = Category }, teams[1], id: rules[1], order: 2));

        Assert.Equal(Contradiction, refused.Refusal);
        Assert.Equal(rules.Select(rule => $"rules.{rule}").Order(), refused.Fields.Order());
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync()).Status);
    }

    [Fact]
    public async Task ARuleNamesOnlyWhatExistsAndMayDecide()
    {
        var team = await CreateTeamAsync();
        var form = Terminal();
        var service = await AddServiceAsync("Terminal fault", form.Definition);
        var place = await Admin.AddFacilityAsync("F-2");
        var technician = await Admin.AddMemberAsync("hand", Role.Technician);
        var wrong = Guid.NewGuid();
        var facility = Organization.FacilityId;
        var cases = new (string Field, object Rule)[]
        {
            ("facilityId", Rule(new { facilityId = wrong }, id: wrong)),
            ("categoryId", Rule(new { categoryId = wrong }, id: wrong)),
            ("definitionId", Rule(new { definitionId = wrong }, id: wrong)),
            ("departmentId", Rule(new { departmentId = wrong }, id: wrong)),
            ("assetId", Rule(new { assetId = wrong }, id: wrong)),
            ("assetId", Rule(new { facilityId = place, assetId = await AddAssetAsync("POS-1") }, id: wrong)),
            ("target", Rule(new { facilityId = place }, team, id: wrong)),
            ("target", Rule(new { }, wrong, id: wrong)),
            ("approvers", Rule(new { facilityId = facility }, approvers: [Approver(technician)], id: wrong)),

            // A text has no closed values, and an option belongs to its field.
            ("answers", Rule(
                new { definitionId = service, answers = new[] { new { fieldId = form.Device, yes = true } } }, id: wrong)),
            ("answers", Rule(
                new { definitionId = service, answers = new[] { new { fieldId = form.Fault, optionId = wrong } } }, id: wrong)),
        };

        foreach (var (field, rule) in cases)
        {
            Assert.Equal(HttpStatusCode.OK, (await SaveRulesAsync(rule)).Status);
            var refused = await PublishAsync();
            Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
            Assert.Equal([$"rules.{wrong}.{field}"], refused.Fields);
        }
    }

    [Fact]
    public async Task AnApproverOfARuleWithoutAFacilityCanDecideSomewhere()
    {
        var elsewhere = await SignInAsync("elsewhere", Role.Planner);
        await MoveRightAsync(elsewhere.Member, await Admin.AddFacilityAsync("F-2"));
        var technician = await SignInAsync("hand", Role.Technician);
        var rule = Guid.NewGuid();

        await SaveRulesAsync(Rule(new { }, approvers: [Approver(technician.Member)], id: rule));
        var refused = await PublishAsync();
        await SaveRulesAsync(Rule(new { }, approvers: [Approver(elsewhere.Member)], id: rule));
        var published = await PublishAsync();

        Assert.Equal([$"rules.{rule}.approvers"], refused.Fields);
        Assert.Equal(HttpStatusCode.OK, published.Status);
    }

    /// <summary>A request always has the type of a service request.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARuleNamesNoApproverWhoMayNotSeeRequests(bool namesTheFacility)
    {
        var limited = await SignInAsync("limited", Role.Planner);
        var rule = Guid.NewGuid();
        object conditions = namesTheFacility ? new { facilityId = Organization.FacilityId } : new { };
        await SaveRulesAsync(Rule(conditions, approvers: [Approver(limited.Member)], id: rule));

        await LimitToAsync(limited.Member, "calibration");
        var refused = await PublishAsync();
        await LimitToAsync(limited.Member, "service_request");
        var published = await PublishAsync();

        Assert.Equal([$"rules.{rule}.approvers"], refused.Fields);
        Assert.Equal(HttpStatusCode.OK, published.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheCategoryOfTheServiceDecidesWhoMayApprove(bool namesTheFacility)
    {
        var (member, stranger) = (await SignInAsync("member", Role.Planner), await SignInAsync("stranger", Role.Planner));
        var service = await AddServiceAsync("Terminal fault", Terminal().Definition);
        await MakeSensitiveAsync(Category, await CreateTeamAsync(member.Member));
        var rule = Guid.NewGuid();
        object conditions = namesTheFacility
            ? new { definitionId = service, facilityId = Organization.FacilityId }
            : new { definitionId = service };

        await SaveRulesAsync(Rule(conditions, approvers: [Approver(stranger.Member)], id: rule));
        var refused = await PublishAsync();
        await SaveRulesAsync(Rule(conditions, approvers: [Approver(member.Member)], id: rule));
        var published = await PublishAsync();

        Assert.Equal([$"rules.{rule}.approvers"], refused.Fields);
        Assert.Equal(HttpStatusCode.OK, published.Status);
    }

    [Fact]
    public async Task TwoOptionsOfOneQuestionNeedAnotherOrder()
    {
        Guid[] teams = [await CreateTeamAsync(), await CreateTeamAsync()];
        var form = Terminal();
        var service = await AddServiceAsync("Terminal fault", form.Definition);
        object For(Guid option) => new
        {
            definitionId = service,
            answers = new[] { new { fieldId = form.Fault, optionId = option } },
        };

        await SaveRulesAsync(Rule(For(form.Paper), teams[0]), Rule(For(form.Other), teams[1]));
        var refused = await PublishAsync();
        await SaveRulesAsync(Rule(For(form.Paper), teams[0]), Rule(For(form.Other), teams[1], order: 2));

        // A later version of the form can allow both options at once.
        Assert.Equal(Contradiction, refused.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await PublishAsync()).Status);
    }

    [Fact]
    public async Task ThePreviewAndTheRequestPickTheSameRule()
    {
        var team = await CreateTeamAsync();
        var form = Terminal();
        var service = await AddServiceAsync("Terminal fault", form.Definition);
        var version = await VersionOfAsync(service);
        var department = await AddDepartmentAsync("SALES", Requester.Member);
        Guid[] rules = [.. Enumerable.Range(0, 4).Select(_ => Guid.NewGuid())];
        var wanted = new[] { new { fieldId = form.Fault, optionId = form.Paper } };
        await PublishRulesAsync(
            Rule(new { }, team, id: rules[0]),
            Rule(new { categoryId = Category }, team, id: rules[1]),
            Rule(new { departmentId = department }, team, id: rules[2], order: 0),
            Rule(new { definitionId = service, answers = wanted }, team, id: rules[3]));
        object[] paper =
        [
            new { fieldId = form.Device, text = "T-1" }, new { fieldId = form.Fault, optionIds = new[] { form.Paper } },
        ];
        object[] other =
        [
            new { fieldId = form.Device, text = "T-1" }, new { fieldId = form.Fault, optionIds = new[] { form.Other } },
            new { fieldId = form.Details, text = "Smoke" },
        ];

        foreach (var (answers, rule) in new[] { (paper, rules[3]), (other, rules[2]) })
        {
            var sent = await AskAsync(Requester.Client, version, answers);
            Assert.True(sent.Status == HttpStatusCode.Created, $"{sent.Status} {sent.Body}");
            Assert.Equal(rule, await RuleOfAsync(sent.Id));
            foreach (var number in new int?[] { null, 1 })
            {
                var preview = await Admin.PostAsync("request-routing/preview", new
                {
                    number,
                    facilityId = Organization.FacilityId,
                    categoryId = Category,
                    definitionId = service,
                    departmentIds = new[] { department },
                    answers,
                });
                Assert.Equal(rule, preview.Body.GetProperty("rule").GetProperty("id").GetGuid());
            }
        }
    }

    [Fact]
    public async Task WithoutARuleThatFitsTheRequestWaitsAsBefore()
    {
        await PublishRulesAsync(Rule(new { categoryId = await AddCategoryAsync("Cleaning") }, await CreateTeamAsync()));

        var sent = await SendAsync(Requester.Client);
        var preview = await Admin.PostAsync(
            "request-routing/preview", new { facilityId = Organization.FacilityId, categoryId = Category });

        Assert.Equal(HttpStatusCode.Created, sent.Status);
        Assert.Null(await RuleOfAsync(sent.Id));
        Assert.Equal(JsonValueKind.Null, preview.Body.GetProperty("rule").ValueKind);
    }

    [Fact]
    public async Task TwoTerminalsOfOneCategoryGoToDifferentTeams()
    {
        Guid[] teams = [await CreateTeamAsync(), await CreateTeamAsync()];
        Guid[] terminals = [await AddAssetAsync("POS-1"), await AddAssetAsync("POS-2")];
        await PublishRulesAsync(
            Rule(new { categoryId = Category, assetId = terminals[0] }, teams[0], estimate: 45),
            Rule(new { categoryId = Category, assetId = terminals[1] }, teams[1]));
        Guid[] sent =
        [
            (await SendAsync(Requester.Client, terminals[0])).Id, (await SendAsync(Requester.Client, terminals[1])).Id,
        ];

        var answers = new[] { await ApproveAsync(Admin, sent[0]), await ApproveAsync(Admin, sent[1]) };

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        foreach (var index in new[] { 0, 1 })
        {
            Assert.Equal(teams[index], await Organization.ExecuteAsync(
                "SELECT team_id FROM org.work_orders WHERE id = $1", sent[index]));
        }

        Assert.Equal(45, await Organization.ExecuteAsync(
            "SELECT estimate_minutes FROM org.work_orders WHERE id = $1", sent[0]));
    }

    [Fact]
    public async Task ARequestFromBeforeTheRulesIsApprovedAsBefore()
    {
        var approver = await SignInAsync("approver", Role.Planner);
        var sent = await SendAsync(Requester.Client);
        await PublishRulesAsync(Rule(
            new { categoryId = Category }, await CreateTeamAsync(), estimate: 45, approvers: [Approver(approver.Member)]));

        var approved = await ApproveAsync(Admin, sent.Id);

        Assert.Equal(HttpStatusCode.OK, approved.Status);
        Assert.IsType<DBNull>(await Organization.ExecuteAsync(
            "SELECT estimate_minutes FROM org.work_orders WHERE id = $1", sent.Id));
    }

    [Fact]
    public async Task ATargetThatIsGoneIsRefusedAtTheLastApproval()
    {
        var team = await CreateTeamAsync();
        await PublishRulesAsync(Rule(new { categoryId = Category }, team));
        var sent = await SendAsync(Requester.Client);
        await Organization.ExecuteAsync("UPDATE org.teams SET is_active = false WHERE id = $1", team);

        var refused = await ApproveAsync(Admin, sent.Id);

        Assert.Equal(WrongTarget, refused.Refusal);
        Assert.Equal(HttpStatusCode.OK, (await ApproveAsync(Admin, sent.Id, await CreateTeamAsync())).Status);
    }

    [Fact]
    public async Task AnAssetOfAnotherFacilityTellsNothing()
    {
        var elsewhere = await AddAssetAsync("POS-9", await Admin.AddFacilityAsync("F-2"));
        await PublishRulesAsync(Rule(new { assetId = elsewhere }, name: "Till of the other house"));

        foreach (var asset in new[] { elsewhere, Guid.NewGuid() })
        {
            var sent = await SendAsync(Requester.Client, asset);
            var preview = await Admin.PostAsync("request-routing/preview", new
            {
                facilityId = Organization.FacilityId,
                categoryId = Category,
                assetId = asset,
            });

            // The same words for a foreign and for an unknown one, without its name or its facility.
            Assert.All([sent, preview], answer =>
            {
                Assert.Equal(WrongTarget, answer.Refusal);
                Assert.Equal(["assetId"], answer.Fields);
                Assert.DoesNotContain("POS-9", answer.Body.ToString(), StringComparison.Ordinal);
                Assert.DoesNotContain("Till", answer.Body.ToString(), StringComparison.Ordinal);
            });
        }
    }

    [Fact]
    public async Task ARulePublishedMeanwhileDoesNotChangeTheRequest()
    {
        Guid[] rules = [Guid.NewGuid(), Guid.NewGuid()];
        var team = await CreateTeamAsync();
        await PublishRulesAsync(Rule(new { categoryId = Category }, team, id: rules[0]));
        await using var publisher = new NpgsqlConnection(Database.SuperuserConnection);
        await publisher.OpenAsync(Token);
        await using var publication = await publisher.BeginTransactionAsync(Token);
        await using (var insert = new NpgsqlCommand(
            """
            INSERT INTO org.request_routing_rule_versions (id, tenant_id, number, rules, published_at)
            SELECT gen_random_uuid(), tenant_id, 2, replace(rules::text, $2, $3)::jsonb, now()
            FROM org.request_routing_rule_versions WHERE tenant_id = $1
            """, publisher, publication)
        {
            Parameters =
            {
                new() { Value = Organization.Id }, new() { Value = rules[0].ToString() }, new() { Value = rules[1].ToString() },
            },
        })
        {
            Assert.Equal(1, await insert.ExecuteNonQueryAsync(Token));
        }

        var during = await SendAsync(Requester.Client);
        await publication.CommitAsync(Token);
        var after = await SendAsync(Requester.Client);

        Assert.Equal(rules[0], await RuleOfAsync(during.Id));
        Assert.Equal(rules[1], await RuleOfAsync(after.Id));
    }

    [Fact]
    public async Task TwoPeopleWhoPublishAtTheSameMomentMakeOneVersion()
    {
        await SaveRulesAsync(Rule(new { categoryId = Category }, await CreateTeamAsync()));
        var version = await RoutingVersionAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 2).Select(
            _ => Admin.PostAsync("request-routing/publish", new { version })));

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(VersionConflict, answers.Single(answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Single(ItemsOf(await Admin.ReadAsync("request-routing/versions")));
    }

    [Theory]
    [InlineData(Role.FacilityAdmin)]
    [InlineData(Role.Planner)]
    [InlineData(Role.Technician)]
    [InlineData(Role.Requester)]
    public async Task OnlyTheOrganizationWritesTheRules(Role role)
    {
        await PublishRulesAsync(Rule(new { categoryId = Category }, await CreateTeamAsync()));
        var person = (await SignInAsync("other", role)).Client;

        Answer[] refused =
        [
            await person.GetAsync("request-routing"),
            await person.PutAsync("request-routing", new { rules = Array.Empty<object>(), version = 2 }),
            await person.PostAsync("request-routing/publish", new { version = 2 }),
            await person.PostAsync(
                "request-routing/preview", new { facilityId = Organization.FacilityId, categoryId = Category }),
            await person.GetAsync("request-routing/versions"),
            await person.GetAsync("request-routing/versions/1"),
        ];

        Assert.All(refused, answer => Assert.Equal(Forbidden, answer.Refusal));
    }
}
