using System.Net;
using System.Net.Http.Headers;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Photos that answer a question of a form: who may use them, and who reads them.</summary>
public sealed class RequestAnswerFileTests(DatabaseFixture database, StorageFixture storage)
    : CatalogTestBase(database), IClassFixture<StorageFixture>
{
    private const string NotSupported = "not_supported";
    private const int MostUnused = 10;
    private static readonly string[] ContentTypes = ["image/jpeg"];
    private readonly Guid photo = Guid.NewGuid();
    private Guid version;

    protected override IReadOnlyDictionary<string, string?> Settings => storage.Settings;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        version = await VersionOfAsync(await AddServiceAsync("Terminal fault", PhotoForm("Photo of the screen")));
    }

    [Fact]
    public async Task APhotoAnswersOneRequestOfItsOwner()
    {
        var other = await SignInAsync("other", Role.Requester);
        var file = (await UploadAsync(Requester.Client)).Id;

        Assert.Equal(NotSupported, CodeOf(await SendAsync(other.Client, file), photo));
        Assert.Equal(NotSupported, CodeOf(await SendAsync(Requester.Client, Guid.NewGuid()), photo));
        Assert.Equal(NotFound, (await other.Client.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await Admin.GetAsync($"files/{file}/content")).Refusal);
        Assert.Equal(NotFound, (await other.Client.DeleteAsync($"files/{file}")).Refusal);

        var sent = await SendAsync(Requester.Client, file);
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        Assert.Equal(["Photo of the screen"], LabelsOf(sent.Body));
        Assert.Equal(NotSupported, CodeOf(await SendAsync(Requester.Client, file), photo));
    }

    [Fact]
    public async Task TwoRequestsAtTheSameMomentDoNotShareAPhoto()
    {
        var file = (await UploadAsync(Requester.Client)).Id;

        var sent = await Task.WhenAll(SendAsync(Requester.Client, file), SendAsync(Requester.Client, file));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.Created);
        Assert.Equal(
            (HttpStatusCode.BadRequest, "validation.failed"),
            Assert.Single(sent, answer => answer.Status != HttpStatusCode.Created).Refusal);
        Assert.Single(ItemsOf(await Requester.Client.ReadAsync("requests/mine")));
    }

    [Fact]
    public async Task APersonKeepsOnlyAFewUnusedPhotos()
    {
        for (var number = 0; number < MostUnused; number++)
        {
            Assert.Equal(HttpStatusCode.Created, (await UploadAsync(Requester.Client)).Status);
        }

        Assert.Equal(
            (HttpStatusCode.Conflict, "request.too_many_photos"), (await UploadAsync(Requester.Client)).Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) / 10 FROM org.files WHERE tenant_id = $1 AND purpose = 'Answer'", Organization.Id));
    }

    [Fact]
    public async Task TheSupportCategoryDoesNotOpenADocumentOfASensitiveOne()
    {
        var handler = await SignInAsync("handler", Role.Planner);
        var support = await SignInAsync("support", Role.Planner);
        var personal = await AddCategoryAsync("Personal");
        Assert.Equal(
            HttpStatusCode.OK, (await MakeSensitiveAsync(personal, await CreateTeamAsync(handler.Member))).Status);
        var closed = await VersionOfAsync(await AddServiceAsync("Certificate", PhotoForm("Document"), personal));
        var open = (await UploadAsync(Requester.Client)).Id;
        var secret = (await UploadAsync(Requester.Client)).Id;
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(Requester.Client, open)).Status);
        var sent = await SendAsync(Requester.Client, secret, closed, personal);
        Assert.Equal(HttpStatusCode.Created, sent.Status);
        await Organization.PassFilesAsync();

        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(support.Email, open));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(support.Email, secret));
        Assert.Equal(HttpStatusCode.NotFound, await StatusOfAsync(Organization.AdminEmail, secret));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(handler.Email, secret));
        Assert.Equal(HttpStatusCode.OK, await StatusOfAsync(Requester.Email, secret));
        Assert.Equal(NotFound, (await support.Client.GetAsync($"work-orders/{sent.Id}/files")).Refusal);
    }

    private object PhotoForm(string label) => FormOf(new
    {
        type = "photo",
        id = photo,
        phase = "Start",
        label,
        isRequired = true,
        contentTypes = ContentTypes,
        largestBytes = 5_000_000,
    });

    private static Task<Answer> UploadAsync(OrganizationClient person) => person.PostAsync(
        "request-catalog/files?name=photo",
        new ByteArrayContent(TestImages.Photo()) { Headers = { ContentType = new MediaTypeHeaderValue("image/jpeg") } });

    private Task<Answer> SendAsync(OrganizationClient person, Guid file, Guid? form = null, Guid? category = null) =>
        AskAsync(person, form ?? version, [new { fieldId = photo, fileId = file }], category);

    private async Task<HttpStatusCode> StatusOfAsync(string email, Guid file)
    {
        using var browser = await Api.SignInAsync(Organization, email);
        using var response = await browser.GetAsync($"/api/v1/orgs/{Organization.Id}/files/{file}/content");
        return response.StatusCode;
    }
}
