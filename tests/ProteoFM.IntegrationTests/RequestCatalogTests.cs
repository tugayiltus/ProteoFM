using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>What the portal shows of the catalog, and what the server takes as answers.</summary>
public sealed class RequestCatalogTests(DatabaseFixture database) : CatalogTestBase(database)
{
    private const string Required = "required";
    private const string NotSupported = "not_supported";
    private static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    [Fact]
    public async Task WithoutACatalogTheSimpleFormWorksAsBefore()
    {
        await AddDraftAsync("Terminal fault", Terminal().Definition);

        var catalog = await CatalogAsync(Requester.Client);
        Assert.Empty(TitlesOf(catalog));
        Assert.Empty(catalog.GetProperty("categories").EnumerateArray());
        var sent = await AskAsync(Requester.Client, null, null);

        Assert.Equal(HttpStatusCode.Created, sent.Status);
        Assert.Equal(JsonValueKind.Null, sent.Body.GetProperty("form").ValueKind);
        Assert.Equal(
            NotSupported, CodeOf(await AskAsync(Requester.Client, null, Terminal().Answers()), "answers"));
    }

    [Fact]
    public async Task EachServiceAsksForItsOwnFields()
    {
        var terminal = Terminal();
        var (pickup, destination, vehicle, van, time) =
            (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var transport = FormOf(
            TextField(pickup, "Pickup"), TextField(destination, "Destination"),
            new
            {
                type = "singleChoice",
                id = vehicle,
                phase = "Start",
                label = "Vehicle",
                isRequired = true,
                options = new[] { new { id = van, label = "Van" }, new { id = Guid.NewGuid(), label = "Truck" } },
            },
            TextField(time, "Time"));
        var first = await AddServiceAsync("Terminal fault", terminal.Definition);
        var second = await AddServiceAsync("Transport", transport);

        Assert.Equal([Label, "Fault", "What happens"], await FieldsAsync(first));
        Assert.Equal(["Pickup", "Destination", "Vehicle", "Time"], await FieldsAsync(second));

        // What was entered for the first service is no answer to the second one.
        var wrong = await AskAsync(Requester.Client, await VersionOfAsync(second), terminal.Answers());
        Assert.Equal(NotSupported, CodeOf(wrong, terminal.Device));

        Assert.Equal(
            HttpStatusCode.Created,
            (await AskAsync(Requester.Client, await VersionOfAsync(first), terminal.Answers())).Status);
        var sent = await AskAsync(
            Requester.Client, await VersionOfAsync(second),
            [
                new { fieldId = pickup, text = "Hall 1" },
                new { fieldId = destination, text = "Hall 2" },
                new { fieldId = vehicle, optionIds = new[] { van } },
                new { fieldId = time, text = "Ten" },
            ]);
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        Assert.Equal(["Pickup", "Destination", "Vehicle", "Time"], LabelsOf(sent.Body));
        Assert.Equal("Van", FieldOf(sent.Body, vehicle).GetProperty("options")[0].GetString());
    }

    [Fact]
    public async Task TheAnswersReachWhoeverHandlesTheRequest()
    {
        var form = Terminal();
        var service = await AddServiceAsync("Terminal fault", form.Definition);
        var sent = await AskAsync(Requester.Client, await VersionOfAsync(service), form.Answers());

        foreach (var body in new[]
        {
            await Requester.Client.ReadAsync($"requests/mine/{sent.Id}"), await Admin.ReadAsync($"work-orders/{sent.Id}"),
        })
        {
            Assert.Equal([Label, "Fault"], LabelsOf(body));
            Assert.Equal("T-17", TextOf(FieldOf(body, form.Device), "text"));
            Assert.Equal("No paper", FieldOf(body, form.Fault).GetProperty("options")[0].GetString());
            Assert.Equal("Terminal fault", TextOf(body.GetProperty("form"), "title"));
        }

        var listed = Assert.Single(ItemsOf(await Requester.Client.ReadAsync("requests/mine")));
        Assert.Equal(TextOf(sent.Body, "number"), TextOf(listed, "number"));
        Assert.DoesNotContain(
            sent.Body.EnumerateObject(),
            field => field.Name is "assignee" or "team" or "department" or "assignment" or "priority" or "workType");
    }

    [Fact]
    public async Task TheServerChecksEveryAnswer()
    {
        var form = Terminal();
        var version = await VersionOfAsync(await AddServiceAsync("Terminal fault", form.Definition));
        var device = new { fieldId = form.Device, text = "T-17" };
        var paper = new { fieldId = form.Fault, optionIds = new[] { form.Paper } };
        var other = new { fieldId = form.Fault, optionIds = new[] { form.Other } };

        await RefusedAsync(Required, form.Device);
        await RefusedAsync(Required, form.Device, paper);
        await RefusedAsync(Required, form.Device, paper, new { fieldId = form.Device, text = " " });

        // The question behind a choice counts only after that choice.
        await RefusedAsync(Required, form.Details, device, other);
        await RefusedAsync(NotSupported, form.Details, device, paper, new { fieldId = form.Details, text = "Smoke" });

        // Neither another kind of value, nor an option or a field that the form does not have.
        await RefusedAsync(NotSupported, form.Device, paper, new { fieldId = form.Device, number = 17 });
        await RefusedAsync(
            NotSupported, form.Fault, device, new { fieldId = form.Fault, optionIds = new[] { Guid.NewGuid() } });
        var unknown = Guid.NewGuid();
        await RefusedAsync(NotSupported, unknown, device, paper, new { fieldId = unknown, text = "x" });
        await RefusedAsync(NotSupported, form.Device, paper, new { fieldId = form.Device, text = "T\0" });
        Assert.Empty(ItemsOf(await Requester.Client.ReadAsync("requests/mine")));

        var sent = await AskAsync(
            Requester.Client, version, [device, other, new { fieldId = form.Details, text = "Smoke" }]);
        Assert.Equal([Label, "Fault", "What happens"], LabelsOf(sent.Body));

        async Task RefusedAsync(string code, Guid field, params object[] answers) =>
            Assert.Equal(code, CodeOf(await AskAsync(Requester.Client, version, answers), field));
    }

    [Fact]
    public async Task AnOldFormTakesNoRequestButItsRequestsStayAsTheyWere()
    {
        var old = Terminal();
        var service = await AddServiceAsync("Terminal fault", old.Definition);
        var first = await VersionOfAsync(service);
        var sent = await AskAsync(Requester.Client, first, old.Answers());
        await SaveDraftAsync(service, Terminal("Serial number").Definition);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(service, "publish")).Status);

        Assert.Equal(
            (HttpStatusCode.Conflict, "request_definition.changed"),
            (await AskAsync(Requester.Client, first, old.Answers())).Refusal);
        Assert.Equal(NotFound, (await Requester.Client.GetAsync($"request-catalog/{service}/versions/1")).Refusal);
        Assert.Equal(["Serial number", "Fault", "What happens"], await FieldsAsync(service, 2));

        await StepAsync(service, "archive");
        var read = await Requester.Client.ReadAsync($"requests/mine/{sent.Id}");
        Assert.Equal([Label, "Fault"], LabelsOf(read));
        Assert.Equal(1, read.GetProperty("form").GetProperty("number").GetInt32());
        Assert.Equal([Label, "Fault"], LabelsOf(await Admin.ReadAsync($"work-orders/{sent.Id}")));
    }

    [Fact]
    public async Task NobodyAsksWithAFormThatIsNotOpen()
    {
        var elsewhere = await Admin.AddFacilityAsync("F2");
        var form = Terminal();
        var foreign = await AddServiceAsync("Other site", form.Definition, facilities: [elsewhere]);
        var archived = await AddServiceAsync("Gone", Terminal().Definition);
        await StepAsync(archived, "archive");
        var here = $"facilityId={Organization.FacilityId}";

        Assert.Empty(TitlesOf(await CatalogAsync(Requester.Client, $"?{here}")));
        Assert.Equal(NotFound, (await Requester.Client.GetAsync($"request-catalog/{foreign}/versions/1?{here}")).Refusal);
        Assert.Equal(NotFound, (await Requester.Client.GetAsync($"request-catalog/{archived}/versions/1")).Refusal);
        Assert.Equal(Forbidden, (await Requester.Client.GetAsync($"request-catalog?facilityId={Guid.NewGuid()}")).Refusal);
        foreach (var version in new[] { await VersionOfAsync(foreign), await VersionOfAsync(archived), Guid.NewGuid() })
        {
            Assert.Equal(WrongTarget, (await AskAsync(Requester.Client, version, form.Answers())).Refusal);
        }

        var open = await VersionOfAsync(await AddServiceAsync("Here", form.Definition));
        var other = await AddCategoryAsync("Cleaning");
        Assert.Equal(WrongTarget, (await AskAsync(Requester.Client, open, form.Answers(), other)).Refusal);
    }

    [Fact]
    public async Task AnOrganizationCanOfferOnlyItsTechnicalServices()
    {
        var cleaning = await AddCategoryAsync("Cleaning");
        await AddServiceAsync("Terminal fault", Terminal().Definition);
        await AddDraftAsync("Window cleaning", Terminal().Definition, cleaning);

        var catalog = await CatalogAsync(Requester.Client);
        Assert.Equal(["Terminal fault"], TitlesOf(catalog));
        Assert.Equal(
            ["Technical support"], catalog.GetProperty("categories").EnumerateArray().Select(row => TextOf(row, "name")));
        Assert.Equal(
            (HttpStatusCode.Conflict, "request_definition.required"),
            (await AskAsync(Requester.Client, null, null)).Refusal);
    }

    [Fact]
    public async Task ADepartmentSeesItsServicesOnly()
    {
        var department = await Admin.PostAsync("departments", new { code = "D", name = "Kitchen" });
        var member = await SignInAsync("cook", Role.Requester);
        Assert.Equal(
            HttpStatusCode.OK,
            (await Admin.PutAsync(
                $"departments/{department.Id}/members",
                new { version = department.Version, memberIds = new[] { member.Member } })).Status);
        await AddServiceAsync("Oven fault", Terminal().Definition, departments: [department.Id]);
        await AddServiceAsync("Lamp fault", Terminal().Definition);

        Assert.Equal(["Lamp fault"], TitlesOf(await CatalogAsync(Requester.Client)));
        Assert.Equal(["Lamp fault", "Oven fault"], TitlesOf(await CatalogAsync(member.Client)));
        Assert.Equal(["Oven fault"], TitlesOf(await CatalogAsync(member.Client, "?search=OVEN")));
        Assert.Empty(TitlesOf(await CatalogAsync(Requester.Client, "?search=oven")));
        Assert.Empty(TitlesOf(await CatalogAsync(member.Client, $"?categoryId={Guid.NewGuid()}")));
    }

    [Fact]
    public async Task ARepeatedRequestIsSentOnce()
    {
        var form = Terminal();
        var version = await VersionOfAsync(await AddServiceAsync("Terminal fault", form.Definition));
        var key = $"{Guid.NewGuid()}";

        var sent = await Task.WhenAll(
            AskAsync(Requester.Client, version, form.Answers(), key: key),
            AskAsync(Requester.Client, version, form.Answers(), key: key));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"),
            Assert.Single(sent, answer => answer.Status != HttpStatusCode.Created).Refusal);
        Assert.Single(ItemsOf(await Requester.Client.ReadAsync("requests/mine")));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.request_answer_sets WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task ThePersonLeavesTheCatalogOfTheOrganizationBehind()
    {
        var form = Terminal();
        var service = await AddServiceAsync("Terminal fault", form.Definition);
        var draft = await AddDraftAsync("New plan", Terminal().Definition);
        var version = await VersionOfAsync(service);
        var second = await TestOrganization.CreateAsync(Database);
        await second.AddMemberAsync(Requester.Email, Role.Requester);
        var person = new OrganizationClient(await Api.SignInAsync(second, Requester.Email), second);
        var admin = new OrganizationClient(await Api.SignInAsync(second), second);

        Assert.Empty(TitlesOf(await CatalogAsync(person)));
        Assert.Empty(TitlesOf(await CatalogAsync(person, "?search=terminal")));
        Assert.Equal(NotFound, (await person.GetAsync($"request-catalog/{service}/versions/1")).Refusal);
        Assert.Empty(ItemsOf(await admin.ReadAsync("request-definitions")));
        Assert.Equal(NotFound, (await admin.GetAsync($"request-definitions/{draft}/draft")).Refusal);
        var category = (await admin.PostAsync("request-categories", new { name = "Support", priority = "Low" })).Id;
        Assert.Equal(
            WrongTarget, (await AskAsync(person, version, form.Answers(), category, facility: second.FacilityId)).Refusal);
    }

    private static JsonElement FieldOf(JsonElement request, Guid id) => request.GetProperty("form").GetProperty("fields")
        .EnumerateArray().Single(row => row.GetProperty("fieldId").GetGuid() == id);

    private async Task<IReadOnlyList<string?>> FieldsAsync(Guid service, int number = 1)
    {
        var form = await Requester.Client.ReadAsync($"request-catalog/{service}/versions/{number}");
        return
        [
            .. form.GetProperty("definition").GetProperty("sections").EnumerateArray()
                .SelectMany(section => section.GetProperty("fields").EnumerateArray()).Select(row => TextOf(row, "label")),
        ];
    }
}
