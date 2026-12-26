using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds a technician and helpers to begin inspections, for work and on their own.</summary>
public abstract class InspectionTestBase(DatabaseFixture database) : ProcedureBindingTestBase(database)
{
    protected const string Inspections = "inspections";

    protected static readonly (HttpStatusCode, string) NotOpen = (HttpStatusCode.Conflict, "inspection.wrong_status");
    protected static readonly (HttpStatusCode, string) Outdated = (HttpStatusCode.Conflict, "version.conflict");

    protected Person Technician { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Technician = await SignInAsync("tech", Role.Technician);
    }

    /// <summary>Work with the procedure that the technician has started.</summary>
    protected async Task<Guid> StartedWorkAsync(Guid procedure)
    {
        var work = await SaveWorkAsync(
            ("procedure", new { procedureId = procedure, number = 1 }),
            ("assignment", new { assigneeId = Technician.Member }));
        await ActAsync(Technician.Client, work, "start");
        return work;
    }

    /// <summary>The open inspection of new work in progress.</summary>
    protected async Task<Guid> OfWorkAsync(Guid procedure) =>
        (await BeginAsync(Technician.Client, new { workOrderId = await StartedWorkAsync(procedure) })).Id;

    /// <summary>An inspection that stands alone and that the technician began.</summary>
    protected async Task<Guid> OwnAsync(Guid procedure) =>
        (await BeginAsync(Technician.Client, Alone(procedure, Technician.Member))).Id;

    protected object Alone(
        Guid procedure, Guid assignee, Guid? facility = null, Guid? location = null, Guid? asset = null,
        DateTimeOffset? dueAt = null) => new
        {
            facilityId = facility ?? Organization.FacilityId,
            locationId = location,
            assetId = asset,
            procedure = new { procedureId = procedure, number = 1 },
            assigneeId = assignee,
            dueAt,
        };

    protected static async Task<Answer> BeginAsync(OrganizationClient person, object body)
    {
        ArgumentNullException.ThrowIfNull(person);
        var created = await person.PostAsync(Inspections, body);
        Assert.True(created.Status == HttpStatusCode.Created, $"inspection: {created.Status} {created.Body}");
        return created;
    }

    /// <summary>Sends a step with the present version of the inspection.</summary>
    protected async Task<Answer> StepAsync(OrganizationClient person, Guid id, string step)
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PostAsync($"{Inspections}/{id}/{step}", new { version = await InspectionVersionAsync(id) });
    }

    protected async Task<Answer> CancelAsync(OrganizationClient person, Guid id)
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PostAsync(
            $"{Inspections}/{id}/cancel", new { version = await InspectionVersionAsync(id), reason = "The pump is gone." });
    }

    /// <summary>Changes the answer of a field from the version that the person has seen. No values take the answer back.</summary>
    protected static Task<Answer> AnswerAsync(
        OrganizationClient person, Guid inspection, Guid field, int version, object? answer)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PutAsync($"{Inspections}/{inspection}/answers/{field}", new { version, answer });
    }

    /// <summary>The first answer of a field.</summary>
    protected async Task<Answer> AnswerAsync(Guid inspection, object answer, Guid field)
    {
        var saved = await AnswerAsync(Technician.Client, inspection, field, 0, answer);
        Assert.True(saved.Status == HttpStatusCode.OK, $"answer: {saved.Status} {saved.Body}");
        return saved;
    }

    protected static object YesNo(Guid field, bool value) => new { type = "boolean", fieldId = field, value };

    protected static JsonElement AnswerOf(JsonElement inspection, Guid field) =>
        inspection.GetProperty("answers").EnumerateArray().Single(
            answer => answer.GetProperty("fieldId").GetGuid() == field);

    protected async Task<int> InspectionVersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.inspections WHERE id = $1", id))!;
}
