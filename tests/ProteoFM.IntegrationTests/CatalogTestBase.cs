using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with the category "Technical support" and a person who asks through the portal.</summary>
public abstract class CatalogTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected const string Label = "Device number";

    protected static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    protected static readonly (HttpStatusCode, string) VersionConflict = (HttpStatusCode.Conflict, "version.conflict");

    protected Person Requester { get; private set; } = null!;

    protected Guid Category { get; private set; }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Requester = await SignInAsync("requester", Role.Requester);
        Category = await AddCategoryAsync("Technical support");
    }

    protected async Task<Guid> AddCategoryAsync(string name) =>
        (await Admin.PostAsync("request-categories", new { name, priority = "High" })).Id;

    /// <summary>A fault of a payment terminal: its number, the kind of fault, and a text for a fault of another kind.</summary>
    protected static TerminalForm Terminal(string label = Label)
    {
        var form = new TerminalForm(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null!);
        return form with
        {
            Definition = FormOf(
                new { type = "text", id = form.Device, phase = "Start", label, isRequired = true },
                new
                {
                    type = "singleChoice",
                    id = form.Fault,
                    phase = "Start",
                    label = "Fault",
                    isRequired = true,
                    options = new[] { new { id = form.Paper, label = "No paper" }, new { id = form.Other, label = "Other" } },
                },
                new
                {
                    type = "text",
                    id = form.Details,
                    phase = "Start",
                    label = "What happens",
                    isRequired = true,
                    visibleWhen = new { type = "option", fieldId = form.Fault, optionId = form.Other },
                }),
        };
    }

    protected static object FormOf(params object[] fields) =>
        new { sections = new[] { new { id = Guid.NewGuid(), title = "Details", fields } } };

    protected static object TextField(Guid id, string label, bool isRequired = true) =>
        new { type = "text", id, phase = "Start", label, isRequired };

    protected async Task<Guid> AddServiceAsync(
        string title, object definition, Guid? category = null, Guid[]? facilities = null, Guid[]? departments = null)
    {
        var id = await AddDraftAsync(title, definition, category, facilities, departments);
        Assert.Equal(HttpStatusCode.OK, (await StepAsync(id, "publish")).Status);
        return id;
    }

    protected async Task<Guid> AddDraftAsync(
        string title, object definition, Guid? category = null, Guid[]? facilities = null, Guid[]? departments = null)
    {
        var created = await Admin.PostAsync("request-definitions", new
        {
            categoryId = category ?? Category,
            title,
            position = 0,
            facilityIds = facilities ?? [],
            departmentIds = departments ?? [],
        });
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        Assert.Equal(HttpStatusCode.OK, (await SaveDraftAsync(created.Id, definition)).Status);
        return created.Id;
    }

    protected async Task<Answer> SaveDraftAsync(Guid service, object definition) => await Admin.PutAsync(
        $"request-definitions/{service}/draft", new { version = await ServiceVersionAsync(service), definition });

    protected async Task<Answer> StepAsync(Guid service, string step) => await Admin.PostAsync(
        $"request-definitions/{service}/{step}", new { version = await ServiceVersionAsync(service) });

    protected async Task<int> ServiceVersionAsync(Guid service) =>
        (await Admin.ReadAsync($"request-definitions/{service}")).GetProperty("version").GetInt32();

    /// <summary>What a request names to be sent with the newest form of a service.</summary>
    protected async Task<Guid> VersionOfAsync(Guid service, int number = 1) =>
        (await Admin.ReadAsync($"request-definitions/{service}/versions/{number}")).GetProperty("versionId").GetGuid();

    protected Task<Answer> AskAsync(
        OrganizationClient person, Guid? version, object[]? answers, Guid? category = null, string? key = null,
        Guid? facility = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync(
            "requests",
            new
            {
                facilityId = facility ?? Organization.FacilityId,
                categoryId = category ?? Category,
                title = "Terminal is dark",
                description = "At the first till.",
                definitionVersionId = version,
                answers,
            },
            key);
    }

    protected static Task<JsonElement> CatalogAsync(OrganizationClient person, string query = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.ReadAsync($"request-catalog{query}");
    }

    protected static IReadOnlyList<string?> TitlesOf(JsonElement catalog) =>
        [.. ItemsOf(catalog.GetProperty("services")).Select(row => TextOf(row, "title"))];

    /// <returns>The label of each stored answer.</returns>
    protected static IReadOnlyList<string?> LabelsOf(JsonElement request) =>
        [.. request.GetProperty("form").GetProperty("fields").EnumerateArray().Select(row => TextOf(row, "label"))];

    /// <returns>The code of the refusal of one field.</returns>
    protected static string? CodeOf(Answer answer, string field)
    {
        ArgumentNullException.ThrowIfNull(answer);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), answer.Refusal);
        return answer.Body.GetProperty("errors").TryGetProperty(field, out var codes) ? codes[0].GetString() : null;
    }

    protected static string? CodeOf(Answer answer, Guid field) => CodeOf(answer, $"answers.{field}");

    protected sealed record TerminalForm(
        Guid Device, Guid Fault, Guid Paper, Guid Other, Guid Details, object Definition)
    {
        public object[] Answers(string device = "T-17") =>
            [new { fieldId = Device, text = device }, new { fieldId = Fault, optionIds = new[] { Paper } }];
    }
}
