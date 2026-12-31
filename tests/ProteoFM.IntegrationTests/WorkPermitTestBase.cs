using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Adds an approver and the helpers for the permits. The type of work of these tests needs nothing until a test says so.</summary>
public abstract class WorkPermitTestBase(DatabaseFixture database, StorageFixture storage)
    : FieldRuleTestBase(database), IClassFixture<StorageFixture>
{
    protected static readonly (HttpStatusCode, string) OwnDecision = (HttpStatusCode.Conflict, "work_permit.own_decision");
    protected static readonly (HttpStatusCode, string) LiftedByWorker =
        (HttpStatusCode.Conflict, "work_permit.lifted_by_worker");

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    private protected PermitOffice Office { get; private set; } = null!;

    protected Person Approver { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Office = new PermitOffice(Organization, Api.Clock);
        Approver = await SignInAsync("approver", Role.FacilityAdmin);
    }

    protected static (HttpStatusCode, string) Conflict(string code) => (HttpStatusCode.Conflict, $"work_permit.{code}");

    /// <summary>A technician who may also approve permits.</summary>
    protected async Task<Person> SignInWithBothAsync(string name)
    {
        var person = await SignInAsync(name, Role.Technician);
        await Organization.GrantAsync(person.Member, Organization.FacilityId, Role.FacilityAdmin);
        return person;
    }

    /// <summary>Work of the technician that is under way, with its started permit.</summary>
    protected async Task<(Guid Work, Guid Permit, Guid Type)> RunningAsync()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        var permit = await OpenAsync(work, type);
        Assert.Equal(HttpStatusCode.OK, (await StartAsync(work)).Status);
        return (work, permit, type);
    }

    protected Task<Guid> OpenAsync(Guid work, Guid type) =>
        Office.OpenAsync(Technician.Client, Approver.Client, work, type, Technician.Member);

    protected Task<Answer> SuspendAsync(Guid permit, OrganizationClient? person = null) => Office.StepAsync(
        person ?? Approver.Client, permit, "suspend", version => new { version, note = "The wind is too strong." });

    protected async Task<Answer> TryResumeAsync(Guid work, OrganizationClient? person = null) =>
        await (person ?? Technician.Client).PostAsync(
            $"work-orders/{work}/resume", new { version = await WorkVersionAsync(work) });

    protected static Task<Answer> NeedAsync(OrganizationClient person, Guid work, string? reason, params Guid[] types)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PutAsync($"work-orders/{work}/permit-requirements", new { permitTypeIds = types, reason });
    }

    protected async Task<string?> StatusOfAsync(Guid work) => TextOf(await WorkAsync(work), "status");

    protected static async Task<IReadOnlyList<string?>> ActionsAsync(OrganizationClient person, Guid permit)
    {
        ArgumentNullException.ThrowIfNull(person);
        return [.. (await person.ReadAsync($"{PermitOffice.Permits}/{permit}")).GetProperty("actions").EnumerateArray()
            .Select(action => action.GetString())];
    }

    protected async Task<long> TimersAsync(Guid work) => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.time_entries WHERE work_order_id = $1 AND ended_at IS NULL", work))!;

    protected static string? StateOf(JsonElement permit) => TextOf(permit.GetProperty("item"), "state");
}
