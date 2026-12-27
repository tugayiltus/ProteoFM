using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// Takes permits through the API in the usual order. The tests of the permits and of every way that starts work use it.
/// </summary>
internal sealed class PermitOffice(TestOrganization organization, TimeProvider clock)
{
    public const string Types = "work-permit-types";
    public const string Permits = "work-permits";

    public static readonly (HttpStatusCode, string) Needed = (HttpStatusCode.Conflict, "work_permit.needed");

    private static readonly string[] Preconditions = ["The gas is measured.", "The extinguisher stands ready."];

    /// <summary>The period of an ordinary permit. It is shorter than the time after which a session ends.</summary>
    public static TimeSpan Period { get; } = TimeSpan.FromMinutes(20);

    public static object Terms(string measure = "Somebody watches the fire.", params Guid[] skillIds) => new
    {
        risks = new[] { "Sparks light the dust." },
        preconditions = Preconditions,
        measures = new[] { measure },
        skillIds,
        longestHours = 8,
    };

    public async Task<Guid> TypeAsync(string key = "hot_work") => (Guid)(await organization.ExecuteAsync(
        "SELECT id FROM org.work_permit_types WHERE tenant_id = $1 AND key = $2", organization.Id, key))!;

    /// <summary>Writes and publishes the terms of a type of the system.</summary>
    public async Task<Guid> PublishAsync(OrganizationClient admin, string key = "hot_work", object? terms = null)
    {
        var type = await TypeAsync(key);
        Require(HttpStatusCode.OK, await admin.PutAsync(
            $"{Types}/{type}/draft", new { version = await TypeVersionAsync(type), terms = terms ?? Terms() }));
        Require(HttpStatusCode.OK, await admin.PostAsync(
            $"{Types}/{type}/publish", new { version = await TypeVersionAsync(type) }));
        return type;
    }

    public async Task<int> TypeVersionAsync(Guid type) => (int)(await organization.ExecuteAsync(
        "SELECT version FROM org.work_permit_types WHERE id = $1", type))!;

    /// <summary>From now on every work of the kind needs a permit of the type.</summary>
    public async Task RequireKindAsync(OrganizationClient admin, Guid type, params Guid[] workTypes) =>
        Require(HttpStatusCode.OK, await admin.PutAsync(
            $"{Types}/{type}/requirements",
            new { version = await TypeVersionAsync(type), workTypeIds = workTypes, categoryIds = Array.Empty<Guid>() }));

    /// <summary>A published type that every work of the kind needs.</summary>
    public async Task<Guid> ProtectAsync(OrganizationClient admin, Guid workType)
    {
        var type = await PublishAsync(admin);
        await RequireKindAsync(admin, type, workType);
        return type;
    }

    public Task<Answer> TryDraftAsync(
        OrganizationClient applicant, Guid work, Guid type, Guid[] crew, DateTimeOffset? from = null, TimeSpan? length = null)
    {
        var start = from ?? clock.GetUtcNow();
        return applicant.PostAsync(Permits, new
        {
            workOrderId = work,
            permitTypeId = type,
            validFrom = start,
            validUntil = start + (length ?? Period),
            extraMeasures = "The valve stays closed.",
            crewIds = crew,
        });
    }

    public async Task<Guid> DraftAsync(
        OrganizationClient applicant, Guid work, Guid type, Guid[] crew, DateTimeOffset? from = null) =>
        IdOf(Require(HttpStatusCode.Created, await TryDraftAsync(applicant, work, type, crew, from)).Body);

    /// <summary>A permit that waits for somebody who reviews it.</summary>
    public async Task<Guid> SubmitAsync(
        OrganizationClient applicant, Guid work, Guid type, Guid[] crew, DateTimeOffset? from = null)
    {
        var permit = await DraftAsync(applicant, work, type, crew, from);
        await StepAsync(applicant, permit, "submit");
        return permit;
    }

    public async Task<Guid> ApproveAsync(
        OrganizationClient applicant, OrganizationClient approver, Guid work, Guid type, Guid[] crew,
        DateTimeOffset? from = null)
    {
        var permit = await SubmitAsync(applicant, work, type, crew, from);
        await ApproveAsync(approver, permit);
        return permit;
    }

    /// <summary>Reviews and approves a permit that was submitted.</summary>
    public async Task ApproveAsync(OrganizationClient approver, Guid permit)
    {
        await StepAsync(approver, permit, "review");
        Require(HttpStatusCode.OK, await SignedAsync(approver, permit, "approve"));
    }

    /// <summary>A permit under which the crew may work.</summary>
    public async Task<Guid> OpenAsync(
        OrganizationClient applicant, OrganizationClient approver, Guid work, Guid type, params Guid[] crew)
    {
        var permit = await ApproveAsync(applicant, approver, work, type, crew);
        Require(HttpStatusCode.OK, await TryStartAsync(applicant, permit));
        return permit;
    }

    public Task<Answer> TryStartAsync(OrganizationClient person, Guid permit, params int[] confirmed) => TryStepAsync(
        person, permit, "start", version => new { version, confirmed = confirmed is [] ? [0, 1] : confirmed });

    /// <summary>Adds a picture to the work and signs the step with it.</summary>
    public async Task<Answer> SignedAsync(OrganizationClient person, Guid permit, string step, Guid? file = null)
    {
        var picture = file ?? await SignAsync(person, await WorkOfAsync(permit));
        return await TryStepAsync(person, permit, step, version => new { version, fileId = picture });
    }

    public static async Task<Guid> SignAsync(OrganizationClient person, Guid work)
    {
        using var body = new ByteArrayContent(TestImages.Photo());
        body.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return Require(HttpStatusCode.Created, await person.PostAsync($"work-orders/{work}/files?name=signature", body)).Id;
    }

    public async Task<Answer> StepAsync(
        OrganizationClient person, Guid permit, string step, Func<int, object>? body = null) =>
        Require(HttpStatusCode.OK, await TryStepAsync(person, permit, step, body));

    public async Task<Answer> TryStepAsync(
        OrganizationClient person, Guid permit, string step, Func<int, object>? body = null)
    {
        var version = await VersionAsync(permit);
        return await person.PostAsync($"{Permits}/{permit}/{step}", body?.Invoke(version) ?? new { version });
    }

    public async Task<int> VersionAsync(Guid permit) =>
        (int)(await organization.ExecuteAsync("SELECT version FROM org.work_permits WHERE id = $1", permit))!;

    public async Task<string?> StateAsync(Guid permit) =>
        (string?)await organization.ExecuteAsync("SELECT state FROM org.work_permits WHERE id = $1", permit);

    /// <summary>What misses for each permit that the work needs. Null when one is valid.</summary>
    public static async Task<IReadOnlyList<string?>> GapsAsync(OrganizationClient person, Guid work) =>
        [.. (await person.ReadAsync($"work-orders/{work}/permits")).GetProperty("needs").EnumerateArray()
            .Select(need => need.GetProperty("gap").GetString())];

    public static Guid IdOf(JsonElement permit) => permit.GetProperty("item").GetProperty("id").GetGuid();

    private static Answer Require(HttpStatusCode status, Answer answer)
    {
        Assert.True(answer.Status == status, $"permit: {answer.Status} {answer.Body}");
        return answer;
    }

    private async Task<Guid> WorkOfAsync(Guid permit) =>
        (Guid)(await organization.ExecuteAsync("SELECT work_order_id FROM org.work_permits WHERE id = $1", permit))!;
}
