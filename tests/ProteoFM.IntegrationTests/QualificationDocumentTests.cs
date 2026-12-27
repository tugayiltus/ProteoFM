using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The document of a qualification: who opens it, and what happens to it.</summary>
[Collection(nameof(RunsAlone))]
public sealed class QualificationDocumentTests(DatabaseFixture database, StorageFixture storage)
    : FileUpkeepTestBase(database, storage), IClassFixture<StorageFixture>
{
    private const string Pdf = "application/pdf";

    private static readonly (HttpStatusCode, string?) NotFound = (HttpStatusCode.NotFound, "not_found");
    private static readonly (HttpStatusCode, string?) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");
    /// <summary>The server found the file and the right to it.</summary>
    private static readonly (HttpStatusCode, string?) Waiting = (HttpStatusCode.Conflict, "file.scan_waiting");

    [Fact]
    public async Task ThePersonAndThePlannersOpenTheDocument()
    {
        var (owner, member) = await JoinAsync("owner", Role.Technician);
        var (stranger, _) = await JoinAsync("stranger", Role.Technician);
        var path = await QualifyAsync(member);

        var row = await SendAsync(Admin, path, Pdf, Harmless);

        var file = row.GetProperty("fileId").GetGuid();
        Assert.Equal("proof.pdf", row.GetProperty("fileName").GetString());
        Assert.Equal(Waiting, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(Waiting, (await owner.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await stranger.GetAsync($"files/{file}/content")).Refusal);
        // It goes only together with the qualification or with a new document.
        Assert.Equal(NotFound, (await Admin.DeleteAsync($"files/{file}")).Refusal);
        Assert.Equal(Forbidden, (await PostAsync(owner, path, Pdf, Harmless)).Refusal);
        Assert.NotEqual(HttpStatusCode.OK, (await PostAsync(Admin, path, "audio/ogg", Harmless)).Status);
    }

    [Fact]
    public async Task ANewDocumentAndTheEndOfTheQualificationDeleteTheOldOne()
    {
        var (_, member) = await JoinAsync("owner", Role.Technician);
        var path = await QualifyAsync(member);
        var first = (await SendAsync(Admin, path, Pdf, Harmless)).GetProperty("fileId").GetGuid();

        var second = (await SendAsync(Admin, path, Pdf, Harmless)).GetProperty("fileId").GetGuid();
        await DeliverAsync();
        await CleanUpAsync();

        Assert.Equal([KeyOf(second)], await Storage.ListAsync(Organization.Id));
        Assert.Equal(NotFound, (await Admin.GetAsync($"files/{first}/content")).Refusal);

        Assert.Equal(HttpStatusCode.OK, (await Admin.DeleteAsync(path)).Status);
        await DeliverAsync();
        await CleanUpAsync();

        Assert.Empty(await Storage.ListAsync(Organization.Id));
        Assert.Equal(0L, await ReadAsync("SELECT count(*) FROM org.files WHERE id = $1", second));
    }

    [Fact]
    public async Task ARefusedDocumentGoesAndTheQualificationStays()
    {
        var (_, member) = await JoinAsync("owner", Role.Technician);
        var path = await QualifyAsync(member);
        await SendAsync(Admin, path, Pdf, Harmful);
        await ScanAsync();

        Api.Clock.Advance(TimeSpan.FromDays(31));
        await CleanUpAsync();

        Assert.Empty(await Storage.ListAsync(Organization.Id));
        Assert.Equal(1L, await ReadAsync(
            "SELECT count(*) FROM org.qualifications WHERE membership_id = $1 AND file_id IS NULL", member));
    }

    private static Task<Answer> PostAsync(OrganizationClient person, string path, string type, string content)
    {
        var body = new ByteArrayContent(Encoding.ASCII.GetBytes(content))
        {
            Headers = { ContentType = new MediaTypeHeaderValue(type) },
        };
        return person.PostAsync($"{path}/document?name=proof.pdf", body);
    }

    private static async Task<JsonElement> SendAsync(
        OrganizationClient person, string path, string type, string content)
    {
        var saved = await PostAsync(person, path, type, content);
        Assert.True(saved.Status == HttpStatusCode.OK, $"document: {saved.Status} {saved.Body}");
        return Assert.Single(saved.Body.EnumerateArray());
    }

    private async Task<(OrganizationClient Client, Guid Member)> JoinAsync(string name, Role role)
    {
        var email = $"{name}@{Organization.Slug}.test";
        await Organization.AddMemberAsync(email, role);
        return (new OrganizationClient(await Api.SignInAsync(Organization, email), Organization),
            await Admin.MemberAsync(email));
    }

    /// <summary>The path of a new qualification.</summary>
    private async Task<string> QualifyAsync(Guid member)
    {
        var type = await ReadAsync(
            "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = 'corrective'", Organization.Id);
        var skill = await Admin.PostAsync(
            "skills", new { name = "High voltage", workTypeIds = new[] { type }, needsQualification = true });
        var saved = await Admin.PostAsync($"workforce/{member}/qualifications", new
        {
            skillId = skill.Id,
            validFrom = DateOnly.FromDateTime(Api.Clock.GetUtcNow().UtcDateTime),
        });
        Assert.Equal(HttpStatusCode.OK, saved.Status);
        return $"workforce/{member}/qualifications/"
            + Assert.Single(saved.Body.EnumerateArray()).GetProperty("id").GetGuid();
    }
}
