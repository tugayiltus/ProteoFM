using System.Net;
using System.Text.Json;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds helpers to fail an inspection and to take its findings through their life.</summary>
public abstract class FindingTestBase(DatabaseFixture database) : InspectionTestBase(database)
{
    protected const string Findings = "findings";

    protected static readonly (HttpStatusCode, string) WrongState = (HttpStatusCode.Conflict, "finding.wrong_state");

    /// <summary>The second person who can verify.</summary>
    protected Person Planner { get; private set; } = null!;

    protected DateTimeOffset InThreeDays => Api.Clock.GetUtcNow().AddDays(3);

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Planner = await SignInAsync("plan", Role.Planner);
    }

    /// <summary>Lets time pass. The people stay signed in, because these tests are not about sessions.</summary>
    protected async Task PassAsync(TimeSpan duration)
    {
        Api.Clock.Advance(duration);
        await Organization.ExecuteAsync(
            "UPDATE identity.sessions SET last_seen_at = $2, expires_at = $3 WHERE tenant_id = $1", Organization.Id,
            Api.Clock.GetUtcNow(), Api.Clock.GetUtcNow().AddHours(1));
    }

    /// <summary>A question that is critical and one that is not.</summary>
    protected Task<Guid> TwoQuestionsAsync() => PublishedWithAsync(
        new { type = "yesNo", id = Seal, phase = "Work", label = "Is the seal dry?", isRequired = true, isCritical = true },
        new { type = "yesNo", id = Noise, phase = "Work", label = "Is it quiet?", isRequired = true });

    /// <summary>Answers both questions and hands the inspection in.</summary>
    protected async Task HandInAsync(Guid inspection, bool isDry = false, bool isQuiet = true)
    {
        await AnswerAsync(inspection, YesNo(Seal, isDry), Seal);
        await AnswerAsync(inspection, YesNo(Noise, isQuiet), Noise);
        var handedIn = await StepAsync(Technician.Client, inspection, "submit");
        Assert.True(handedIn.Status == HttpStatusCode.OK, $"submit: {handedIn.Status} {handedIn.Body}");
    }

    /// <summary>An inspection of its own whose critical question failed, and the finding of it.</summary>
    protected async Task<(Guid Inspection, Guid Finding)> CriticalFindingAsync()
    {
        var inspection = await OwnAsync(await TwoQuestionsAsync());
        await HandInAsync(inspection);
        return (inspection, Assert.Single(await FindingsOfAsync(inspection)).GetProperty("id").GetGuid());
    }

    protected async Task<IReadOnlyList<JsonElement>> FindingsOfAsync(Guid inspection) =>
        ItemsOf(await Admin.ReadAsync($"{Findings}?inspectionId={inspection}"));

    /// <summary>A finding that the administrator wrote down at the facility.</summary>
    /// <summary>Work under way in a category that only the technician and the planner <paramref name="handler"/> handle.</summary>
    protected async Task<Guid> SensitiveWorkAsync(Person handler, Guid? procedure = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var category = await CategoryAsync();
        var work = procedure is { } id
            ? await SaveWorkAsync(
                ("procedure", new { procedureId = id, number = 1 }), ("categoryId", category),
                ("assignment", new { assigneeId = Technician.Member }))
            : await SaveWorkAsync(("categoryId", category), ("assignment", new { assigneeId = Technician.Member }));
        await ActAsync(Technician.Client, work, "start");
        await HideAsync(category, handler);
        return work;
    }

    protected async Task<Guid> CategoryAsync() => (await Admin.PostAsync(
        "request-categories", new { name = $"Private {Guid.NewGuid():N}", priority = "High" })).Id;

    /// <summary>From now on only the technician and this planner handle the category.</summary>
    protected async Task HideAsync(Guid category, Person handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var team = await CreateTeamAsync(handler.Member, Technician.Member);
        var hidden = await MakeSensitiveAsync(category, team);
        Assert.True(hidden.Status == HttpStatusCode.OK, $"category: {hidden.Status} {hidden.Body}");
    }

    protected static async Task<Guid> WriteAtWorkAsync(OrganizationClient person, Guid work, string title)
    {
        ArgumentNullException.ThrowIfNull(person);
        var created = await person.PostAsync(Findings, new { title, severity = "High", workOrderId = work });
        Assert.True(created.Status == HttpStatusCode.Created, $"finding: {created.Status} {created.Body}");
        return created.Id;
    }

    protected async Task<Guid> WrittenAsync(string title = "The door sticks.")
    {
        var created = await Admin.PostAsync(
            Findings, new { title, severity = "Medium", locationId = Organization.FacilityId });
        Assert.True(created.Status == HttpStatusCode.Created, $"finding: {created.Status} {created.Body}");
        return created.Id;
    }

    protected async Task<Answer> TryAssignFindingAsync(
        OrganizationClient person, Guid id, Guid responsible, DateTimeOffset? dueAt = null, string severity = "Critical")
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PostAsync($"{Findings}/{id}/assign", new
        {
            version = await FindingVersionAsync(id),
            severity,
            responsibleId = responsible,
            dueAt = dueAt ?? InThreeDays,
        });
    }

    protected async Task AssignFindingAsync(Guid id, Guid responsible, DateTimeOffset? dueAt = null) =>
        Done(await TryAssignFindingAsync(Admin, id, responsible, dueAt));

    protected async Task<Answer> TryCorrectAsync(OrganizationClient person, Guid id, string correction = "New seal.")
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PostAsync($"{Findings}/{id}/correct", new
        {
            version = await FindingVersionAsync(id),
            rootCause = "The seal was old.",
            correction,
            prevention = "Change it every year.",
        });
    }

    protected async Task<Answer> CorrectAsync(OrganizationClient person, Guid id, string correction = "New seal.") =>
        Done(await TryCorrectAsync(person, id, correction));

    protected static Task<Answer> CreateOrderAsync(OrganizationClient person, Guid id)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync($"{Findings}/{id}/create-order", new { });
    }

    /// <summary>The corrective work that a finding names, or null.</summary>
    protected static Guid? OrderOf(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var work = answer.Body.GetProperty("item").GetProperty("correctiveWork");
        return work.ValueKind == JsonValueKind.Null ? null : work.GetProperty("details").GetProperty("workOrderId").GetGuid();
    }

    protected async Task<Answer> TryVerifyAsync(OrganizationClient person, Guid id, bool passed = true)
    {
        ArgumentNullException.ThrowIfNull(person);
        return await person.PostAsync(
            $"{Findings}/{id}/verify", new { version = await FindingVersionAsync(id), passed, reason = "Looked at it." });
    }

    protected async Task<Answer> VerifyAsync(OrganizationClient person, Guid id, bool passed = true) =>
        Done(await TryVerifyAsync(person, id, passed));

    /// <summary>A critical finding whose correction the technician handed over.</summary>
    protected async Task<(Guid Inspection, Guid Finding)> CorrectedFindingAsync()
    {
        var (inspection, id) = await CriticalFindingAsync();
        await AssignFindingAsync(id, Technician.Member);
        await CorrectAsync(Technician.Client, id);
        return (inspection, id);
    }

    protected static Answer Done(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        Assert.True(answer.Status == HttpStatusCode.OK, $"finding: {answer.Status} {answer.Body}");
        return answer;
    }

    protected static string? StateOf(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return StateOf(answer.Body);
    }

    /// <summary>What is wrong with a field of a body.</summary>
    protected static string? CodeOf(Answer answer, string field)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Body.GetProperty("errors").GetProperty(field)[0].GetString();
    }

    protected static string? StateOf(JsonElement finding) => TextOf(finding.GetProperty("item"), "state");

    protected Task<JsonElement> ReadFindingAsync(Guid id) => Admin.ReadAsync($"{Findings}/{id}");

    protected async Task<int> FindingVersionAsync(Guid id) =>
        (int)(await Organization.ExecuteAsync("SELECT version FROM org.findings WHERE id = $1", id))!;
}
