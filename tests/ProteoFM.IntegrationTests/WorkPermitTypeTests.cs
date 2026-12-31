using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The types of permits of an organization, their versions and what needs them.</summary>
public sealed class WorkPermitTypeTests(DatabaseFixture database, StorageFixture storage)
    : WorkPermitTestBase(database, storage)
{
    [Fact]
    public async Task EveryOrganizationHasTheThreeTypesOfTheSystem()
    {
        var types = ItemsOf(await Admin.ReadAsync($"{PermitOffice.Types}?pageSize=50"));

        Assert.Equal(
            ["confined_space", "hot_work", "work_at_height"],
            types.Select(type => TextOf(type, "key")).Order(StringComparer.Ordinal));
        Assert.All(types, type => Assert.Equal(JsonValueKind.Null, type.GetProperty("publishedNumber").ValueKind));
    }

    [Fact]
    public async Task AnOrganizationWritesItsOwnType()
    {
        var created = await Admin.PostAsync(PermitOffice.Types, new { name = "Digging" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Equal(
            Taken, (await Admin.PostAsync(PermitOffice.Types, new { name = "digging" })).Refusal);
        var type = PermitOffice.IdOf(created.Body);

        var renamed = await Admin.PutAsync($"{PermitOffice.Types}/{type}", new
        {
            version = await Office.TypeVersionAsync(type),
            name = "Digging by machine",
            isActive = false,
        });

        Assert.Equal(HttpStatusCode.OK, renamed.Status);
        Assert.Equal("Digging by machine", TextOf(renamed.Body.GetProperty("item"), "name"));
    }

    [Fact]
    public async Task ANewNameIsComparedWithoutCapitalLettersButNotWithItself()
    {
        await Admin.PostAsync(PermitOffice.Types, new { name = "Digging" });
        var type = PermitOffice.IdOf((await Admin.PostAsync(PermitOffice.Types, new { name = "Lifting" })).Body);

        var taken = await RenameAsync("DIGGING");
        var own = await RenameAsync("LIFTING");

        Assert.Equal(Taken, taken.Refusal);
        Assert.Equal(HttpStatusCode.OK, own.Status);

        async Task<Answer> RenameAsync(string name) => await Admin.PutAsync(
            $"{PermitOffice.Types}/{type}",
            new { version = await Office.TypeVersionAsync(type), name, isActive = true });
    }

    [Fact]
    public async Task ATypeOfTheSystemKeepsItsName()
    {
        var type = await Office.TypeAsync();

        var refused = await Admin.PutAsync(
            $"{PermitOffice.Types}/{type}",
            new { version = await Office.TypeVersionAsync(type), name = "Fire", isActive = true });

        Assert.Equal((HttpStatusCode.Conflict, "work_permit_type.system"), refused.Refusal);
    }

    /// <summary>Every version keeps its terms, so that an old permit still says what was agreed.</summary>
    [Fact]
    public async Task APublishedVersionNeverChanges()
    {
        var type = await Office.PublishAsync(Admin);
        await Office.PublishAsync(Admin, terms: PermitOffice.Terms("Two people watch the fire."));

        var versions = ItemsOf(await Admin.ReadAsync($"{PermitOffice.Types}/{type}/versions"));

        Assert.Equal([2, 1], versions.Select(version => version.GetProperty("number").GetInt32()));
        Assert.Contains("Somebody watches the fire.", versions[1].GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AVersionNeedsRisksPreconditionsAndMeasures()
    {
        var type = await Office.TypeAsync();
        var saved = await Admin.PutAsync($"{PermitOffice.Types}/{type}/draft", new
        {
            version = await Office.TypeVersionAsync(type),
            terms = new
            {
                risks = Array.Empty<string>(),
                preconditions = Array.Empty<string>(),
                measures = Array.Empty<string>(),
                skillIds = Array.Empty<Guid>(),
                longestHours = 8,
            },
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);

        var refused = await Admin.PostAsync(
            $"{PermitOffice.Types}/{type}/publish", new { version = await Office.TypeVersionAsync(type) });

        Assert.Equal((HttpStatusCode.Conflict, "work_permit_type.incomplete"), refused.Refusal);
    }

    /// <summary>Otherwise nobody could ask for the permit that the work needs.</summary>
    [Fact]
    public async Task OnlyAPublishedTypeIsRequiredAndARequiredTypeStaysActive()
    {
        var type = await Office.TypeAsync();
        var early = await Admin.PutAsync($"{PermitOffice.Types}/{type}/requirements", new
        {
            version = await Office.TypeVersionAsync(type),
            workTypeIds = new[] { WorkType },
            categoryIds = Array.Empty<Guid>(),
        });
        Assert.Equal((HttpStatusCode.Conflict, "work_permit_type.not_published"), early.Refusal);
        await Office.ProtectAsync(Admin, WorkType);

        var refused = await Admin.PutAsync(
            $"{PermitOffice.Types}/{type}", new { version = await Office.TypeVersionAsync(type), isActive = false });

        Assert.Equal((HttpStatusCode.Conflict, "work_permit_type.required"), refused.Refusal);
    }

    [Fact]
    public async Task OnlyAdministratorsOfTheOrganizationChangeTypes()
    {
        var type = await Office.TypeAsync();
        var version = await Office.TypeVersionAsync(type);

        Assert.Equal(HttpStatusCode.OK, (await Technician.Client.GetAsync(PermitOffice.Types)).Status);
        Assert.Equal(Forbidden, (await Technician.Client.PostAsync(PermitOffice.Types, new { name = "Digging" })).Refusal);
        Assert.Equal(Forbidden, (await Technician.Client.PutAsync(
            $"{PermitOffice.Types}/{type}/draft", new { version, terms = PermitOffice.Terms() })).Refusal);
    }

    private static readonly (HttpStatusCode, string) Taken = (HttpStatusCode.Conflict, "work_permit_type.name_taken");
}
