using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds helpers to publish procedures and to save templates that name them.</summary>
public abstract class ProcedureBindingTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected const string Templates = "work-order-templates";

    /// <summary>The two questions of every published procedure.</summary>
    protected static readonly Guid Seal = new("00000200-0000-0000-0000-000000000001");
    protected static readonly Guid Noise = new("00000200-0000-0000-0000-000000000002");

    protected static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "work_order.wrong_target");

    protected static readonly (HttpStatusCode, string) WrongStatus = (HttpStatusCode.Conflict, "work_order.wrong_status");
    protected static readonly (HttpStatusCode, string) Archived = (HttpStatusCode.Conflict, "procedure.archived");
    protected static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    protected static Dictionary<string, object?> Changed(
        Dictionary<string, object?> body, params (string Field, object? Value)[] changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var result = new Dictionary<string, object?>(body);
        foreach (var (field, value) in changes)
        {
            result[field] = value;
        }

        return result;
    }

    protected static object FollowUp(Guid field, Guid template) => new { fieldId = field, templateId = template };

    /// <summary>A procedure whose first version asks the given question.</summary>
    protected async Task<Guid> PublishedAsync(string label = "Is the seal dry?")
    {
        var code = $"P-{Guid.NewGuid():N}"[..12];
        var created = await Admin.PostAsync("procedures", new { code, title = "Check the pump" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        await PublishAsync(created.Id, label);
        return created.Id;
    }

    /// <summary>A procedure whose first version has the given fields in one section.</summary>
    protected async Task<Guid> PublishedWithAsync(params object[] fields)
    {
        var code = $"P-{Guid.NewGuid():N}"[..12];
        var created = await Admin.PostAsync("procedures", new { code, title = "Check the pump" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        await PublishFieldsAsync(created.Id, fields);
        return created.Id;
    }

    protected Task PublishAsync(Guid procedure, string label) => PublishFieldsAsync(
        procedure,
        new { type = "yesNo", id = Seal, phase = "Work", label, isRequired = true },
        new { type = "yesNo", id = Noise, phase = "Work", label = "Is it quiet?" });

    protected async Task PublishFieldsAsync(Guid procedure, params object[] fields)
    {
        var path = $"procedures/{procedure}";
        var saved = await Admin.PutAsync($"{path}/draft", new
        {
            version = await ProcedureVersionAsync(procedure),
            definition = new
            {
                sections = new[]
                {
                    new { id = new Guid("00000200-0000-0000-0000-000000000009"), title = "Pump", fields },
                },
            },
        });
        Assert.True(saved.Status == HttpStatusCode.OK, $"draft: {saved.Status} {saved.Body}");
        var published = await Admin.PostAsync(
            $"{path}/publish", new { version = await ProcedureVersionAsync(procedure) });
        Assert.True(published.Status == HttpStatusCode.OK, $"publish: {published.Status} {published.Body}");
    }

    protected async Task ArchiveAsync(Guid procedure) => Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync(
        $"procedures/{procedure}/archive", new { version = await ProcedureVersionAsync(procedure) })).Status);

    protected Dictionary<string, object?> Template(string name, params (string Field, object? Value)[] changes) =>
        Changed(
            new Dictionary<string, object?>
            {
                ["name"] = name,
                ["title"] = "Check the pump",
                ["description"] = "Behind the door.",
                ["workTypeId"] = WorkType,
                ["priority"] = "High",
            },
            changes);

    protected async Task<Answer> SaveTemplateAsync(string name, params (string Field, object? Value)[] changes)
    {
        var created = await Admin.PostAsync(Templates, Template(name, changes));
        Assert.True(created.Status == HttpStatusCode.Created, $"template: {created.Status} {created.Body}");
        return created;
    }

    protected Dictionary<string, object?> Work(params (string Field, object? Value)[] changes) => Changed(
        new Dictionary<string, object?>
        {
            ["facilityId"] = Organization.FacilityId,
            ["workTypeId"] = WorkType,
            ["priority"] = "Medium",
            ["title"] = "Pump leaks",
            ["description"] = "Water below the pump.",
        },
        changes);

    protected async Task<Guid> SaveWorkAsync(params (string Field, object? Value)[] changes)
    {
        var created = await Admin.PostAsync("work-orders", Work(changes));
        Assert.True(created.Status == HttpStatusCode.Created, $"work: {created.Status} {created.Body}");
        return created.Id;
    }

    protected async Task<Answer> BindAsync(OrganizationClient person, Guid work, object? procedure)
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PutAsync($"work-orders/{work}/procedure", new
        {
            version = await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", work),
            procedure,
        });
    }

    protected static async Task<(int Number, string? Question)> QuestionAsync(OrganizationClient person, Guid work)
    {
        ArgumentNullException.ThrowIfNull(person);
        var read = await person.ReadAsync($"work-orders/{work}/procedure");
        return (read.GetProperty("number").GetInt32(), TextOf(
            read.GetProperty("definition").GetProperty("sections")[0].GetProperty("fields")[0], "label"));
    }

    protected async Task<JsonElement> WorkAsync(Guid id) => await Admin.ReadAsync($"work-orders/{id}");

    private async Task<int> ProcedureVersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.procedures WHERE id = $1", id))!;
}
