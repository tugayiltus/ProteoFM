using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>An organization with one service that is open to guests, and people who have no account.</summary>
public abstract class GuestTestBase(DatabaseFixture database) : RoutingTestBase(database)
{
    protected const string CodeMark = "/guest/requests/new#code=";
    protected const string Words = "The door of the lift stays open.";

    protected static readonly (HttpStatusCode, string) InvalidLink = (HttpStatusCode.BadRequest, "guest.invalid");
    protected static readonly (HttpStatusCode, string) UnknownKey = (HttpStatusCode.NotFound, "guest.unknown");
    protected static readonly (HttpStatusCode, string) LimitReached = (HttpStatusCode.Conflict, "guest.limit");

    protected Guid Service { get; private set; }

    /// <summary>The published form of the service. It has one text that may stay empty.</summary>
    protected Guid ServiceVersion { get; private set; }

    /// <summary>Somebody who has never signed in.</summary>
    protected BrowserClient Guest { get; private set; } = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Service = await AddServiceAsync("Report a fault", FormOf(TextField(Guid.NewGuid(), Label, isRequired: false)));
        ServiceVersion = await VersionOfAsync(Service);
        Guest = Api.CreateBrowser();
    }

    protected Task<Answer> PostLinkAsync(
        OrganizationClient person, Guid[] services, Guid? location = null, int? days = null, Guid? facility = null,
        string? key = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        return person.PostAsync("guest-links", new
        {
            facilityId = facility ?? Organization.FacilityId,
            locationId = location,
            definitionIds = services,
            validDays = days,
        }, key);
    }

    protected async Task<OpenLink> OpenLinkAsync(
        Guid? location = null, int? days = null, Guid? facility = null, params Guid[] services)
    {
        var created = await PostLinkAsync(
            Admin, services is { Length: > 0 } ? services : [Service], location, days, facility);
        Assert.True(created.Status == HttpStatusCode.Created, $"{created.Status} {created.Body}");
        return new OpenLink(
            created.Body.GetProperty("link").GetProperty("id").GetGuid(),
            TextOf(created.Body, "address")!.Split(CodeMark)[1]);
    }

    protected Task<Answer> RevokeAsync(OpenLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return Admin.PostAsync($"guest-links/{link.Id}/revoke", new { version = 1 });
    }

    /// <summary>What the browser of a guest makes for each request.</summary>
    protected static string NewSendKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    protected static Task<Answer> CallAsync(BrowserClient browser, string action, object body)
    {
        ArgumentNullException.ThrowIfNull(browser);
        return OrganizationClient.AnswerAsync(browser.PostAsync($"/api/v1/guest/requests{action}", body));
    }

    protected Task<Answer> PreviewAsync(string? code) => CallAsync(Guest, "/preview", new { code });

    protected Task<Answer> SendAsGuestAsync(
        string? code, string? sendKey = null, Guid? version = null, object[]? answers = null, Guid[]? photos = null,
        string title = "Lift", BrowserClient? browser = null) => CallAsync(browser ?? Guest, string.Empty, new
        {
            code,
            sendKey = sendKey ?? NewSendKey(),
            definitionVersionId = version ?? ServiceVersion,
            title,
            description = Words,
            answers = answers ?? [],
            photoIds = photos ?? [],
        });

    /// <returns>The key with which the guest follows the request.</returns>
    protected async Task<string> SentAsync(string code)
    {
        var sent = await SendAsGuestAsync(code);
        Assert.True(sent.Status == HttpStatusCode.OK, $"{sent.Status} {sent.Body}");
        return TextOf(sent.Body, "trackingKey")!;
    }

    protected Task<Answer> StatusAsync(string? key) => CallAsync(Guest, "/status", new { key });

    protected Task<Answer> AddPhotoAsync(string code, string sendKey, string name = "door.jpg")
    {
        var content = new ByteArrayContent(TestImages.Photo());
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        content.Headers.Add("X-Guest-Code", code);
        content.Headers.Add("X-Guest-Send-Key", sendKey);
        return CallAsync(Guest, $"/photos?name={name}", content);
    }

    protected async Task<long> CountRequestsAsync() => (long)(await Organization.ExecuteAsync(
        "SELECT count(*) FROM org.work_orders WHERE tenant_id = $1 AND is_request", Organization.Id))!;

    protected async Task<Guid> OnlyRequestAsync() => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_orders WHERE tenant_id = $1 AND is_request", Organization.Id))!;

    protected static IEnumerable<string> NamesOf(JsonElement body) => body.EnumerateObject().Select(field => field.Name).Order();

    protected sealed record OpenLink(Guid Id, string Code);
}
