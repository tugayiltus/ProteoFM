using System.Net;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// An organization with two sites, a team in each, an asset that is down, one request that waits and one piece of work
/// in a queue. Two of them have the same names and codes, so only the identifiers tell their records apart.
/// </summary>
public sealed class CoreScenario
{
    private CoreScenario(TestOrganization organization, OrganizationClient admin) =>
        (Organization, Admin) = (organization, admin);

    public TestOrganization Organization { get; }

    public OrganizationClient Admin { get; }

    /// <summary>Plans work in the first site and does the work of the team in the second one.</summary>
    public OrganizationClient Both { get; private set; } = null!;

    public Guid BothMember { get; private set; }

    /// <summary>A technician of both teams.</summary>
    public Guid Colleague { get; private set; }

    public OrganizationClient Requester { get; private set; } = null!;

    public Guid FirstSite => Organization.FacilityId;

    public Guid SecondSite { get; private set; }

    public Guid FirstTeam { get; private set; }

    public Guid SecondTeam { get; private set; }

    /// <summary>Stands in the second site and does not run.</summary>
    public Guid Asset { get; private set; }

    public Guid WorkType { get; private set; }

    public Guid RequestCategory { get; private set; }

    /// <summary>Waits for a decision. It names the asset.</summary>
    public Guid Request { get; private set; }

    /// <summary>Open work on the asset, in the queue of the second team.</summary>
    public Guid Work { get; private set; }

    /// <summary>Every record that must never be seen in another organization.</summary>
    public IReadOnlyList<Guid> Records =>
    [
        FirstSite, SecondSite, FirstTeam, SecondTeam, BothMember, Colleague, Asset, WorkType, RequestCategory, Request, Work,
    ];

    /// <param name="database">The database of the tests.</param>
    /// <param name="api">The API that every change goes through.</param>
    /// <param name="person">The address of the person with two roles. The same one can be in several organizations.</param>
    public static async Task<CoreScenario> CreateAsync(DatabaseFixture database, ApiHost api, string person)
    {
        ArgumentNullException.ThrowIfNull(api);
        var organization = await TestOrganization.CreateAsync(database);
        var scenario = new CoreScenario(
            organization, new OrganizationClient(await api.SignInAsync(organization), organization));
        await scenario.AddPeopleAsync(api, person);
        await scenario.AddRecordsAsync();
        return scenario;
    }

    private async Task AddPeopleAsync(ApiHost api, string person)
    {
        SecondSite = await Admin.AddFacilityAsync("SECOND");
        await Organization.AddMemberAsync(person, Role.Planner);
        BothMember = await Admin.MemberAsync(person);
        await Organization.GrantAsync(BothMember, SecondSite, Role.Technician);
        Colleague = await Admin.AddMemberAsync("colleague", Role.Technician);
        await Organization.GrantAsync(Colleague, SecondSite, Role.Technician);
        var requester = await Admin.AddMemberAsync("requester", Role.Requester);
        await Organization.GrantAsync(requester, SecondSite, Role.Requester);

        FirstTeam = await AddTeamAsync(FirstSite, Colleague);
        SecondTeam = await AddTeamAsync(SecondSite, BothMember, Colleague);
        Both = new OrganizationClient(await api.SignInAsync(Organization, person), Organization);
        Requester = new OrganizationClient(
            await api.SignInAsync(Organization, $"requester@{Organization.Slug}.test"), Organization);
    }

    private async Task AddRecordsAsync()
    {
        WorkType = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", Organization.Id))!;
        var category = await CreateAsync(Admin, "asset-categories", new { code = "PUMP", name = "Pumps" });
        Asset = await CreateAsync(Admin, "assets", new
        {
            code = "P-1",
            name = "Pump",
            categoryId = category,
            facilityId = SecondSite,
            criticality = "Critical",
        });
        var down = await Admin.PostAsync($"assets/{Asset}/operating-status", new { version = 1, status = "Down" });
        Assert.Equal(HttpStatusCode.OK, down.Status);

        RequestCategory = await CreateAsync(Admin, "request-categories", new { name = "Water", priority = "High" });
        Request = await CreateAsync(Requester, "requests", new
        {
            facilityId = SecondSite,
            assetId = Asset,
            categoryId = RequestCategory,
            title = "The pump stands still",
            description = "No water since this morning.",
        });
        Work = await CreateAsync(Admin, "work-orders", new
        {
            facilityId = SecondSite,
            assetId = Asset,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assignment = new { teamId = SecondTeam },
        });
    }

    private async Task<Guid> AddTeamAsync(Guid facilityId, params Guid[] memberIds)
    {
        var team = await Admin.PostAsync("teams", new { facilityId, name = "Mechanics" });
        Assert.Equal(HttpStatusCode.Created, team.Status);
        var saved = await Admin.PutAsync($"teams/{team.Id}/members", new { version = team.Version, memberIds });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        return team.Id;
    }

    private static async Task<Guid> CreateAsync(OrganizationClient person, string path, object body)
    {
        var created = await person.PostAsync(path, body);
        Assert.True(created.Status == HttpStatusCode.Created, $"{path}: {created.Status} {created.Body}");
        return created.Id;
    }
}
