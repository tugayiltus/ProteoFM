using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Joining;
using ProteoFM.Modules.Platform;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// One language for each person, whoever caused the text. Runs alone, because the worker takes the events of every
/// organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class LanguageTests(DatabaseFixture database, MailFixture mail)
    : WorkOrderTestBase(database), IClassFixture<MailFixture>
{
    private const string Profile = "/api/v1/profile";
    private const string Choice = $"{Profile}/language";
    private const string Export = "reports/work-orders/export?format=Csv";
    private const string GermanStatus = "Status";
    private const string TurkishStatus = "Durum";
    private const int Rounds = 8;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
    }

    [Theory]
    [InlineData("de", "fr;q=0.9, en;q=0.5", "es", "Nummer;")]
    [InlineData(null, "ja, en;q=0.4, tr-TR;q=0.9", "es", "Numara;")]
    [InlineData(null, "ja, *;q=0.5", "de", "Nummer;")]
    [InlineData(null, null, "tr", "Numara;")]
    public async Task TheServerFollowsTheOrderOfTheChoice(
        string? saved, string? asked, string organization, string expected)
    {
        await SetOrganizationAsync(organization);
        using var browser = await SignInAsync(saved);
        browser.AcceptLanguage = asked;

        var followed = await ReadTextAsync(browser, Address(Export));
        var opened = await ReadTextAsync(browser, Address($"{Export}&language=en"));

        Assert.StartsWith(expected, followed.TrimStart('\uFEFF'), StringComparison.Ordinal);
        Assert.StartsWith("Number;", opened.TrimStart('\uFEFF'), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANewChoiceIsKeptWithoutAVersionAndChangesNothingElse()
    {
        using var browser = await SignInAsync("tr");
        var id = await CreateWorkAsync();
        var before = await browser.GetJsonAsync(Address($"work-orders/{id}"));
        var profile = await browser.GetJsonAsync(Profile);

        using var changed = await browser.PutAsync(Choice, new { locale = "de" });
        using var repeated = await browser.PutAsync(Choice, new { locale = "de" });

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (changed.StatusCode, repeated.StatusCode));
        var saved = await browser.GetJsonAsync(Profile);
        Assert.Equal("de", saved.GetProperty("locale").GetString());
        Assert.Equal(profile.GetProperty("version").GetInt32() + 1, saved.GetProperty("version").GetInt32());
        Assert.Equal(TextOf(profile, "displayName"), TextOf(saved, "displayName"));
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'profile.updated'",
            Organization.Id));

        // The same address answers with the same fields and values: only the client writes in a language.
        var after = await browser.GetJsonAsync(Address($"work-orders/{id}"));
        Assert.True(JsonElement.DeepEquals(before, after));
    }

    [Theory]
    [InlineData("xx")]
    [InlineData("DE")]
    [InlineData("../en")]
    [InlineData("")]
    public async Task ALanguageOutsideTheListIsRefused(string locale)
    {
        using var browser = await SignInAsync("tr");

        using var saved = await browser.PutAsync(Choice, new { locale });
        using var pdf = await browser.GetAsync(
            Address($"work-orders/{await CreateWorkAsync()}/pdf?language={Uri.EscapeDataString($"x{locale}")}"));

        Assert.Equal(HttpStatusCode.BadRequest, saved.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, pdf.StatusCode);
        Assert.Equal("tr", TextOf(await browser.GetJsonAsync(Profile), "locale"));
    }

    [Fact]
    public async Task TwoPeopleAtTheSameTimeEachReadTheirOwnLanguage()
    {
        using var turkish = await SignInAsync("tr");
        using var german = await SignInAsync("de");
        var id = await CreateWorkAsync();
        var pdf = Address($"work-orders/{id}/pdf");

        for (var round = 0; round < Rounds; round++)
        {
            var pages = await Task.WhenAll(ReadPdfAsync(turkish, pdf), ReadPdfAsync(german, pdf));
            var files = await Task.WhenAll(
                ReadTextAsync(turkish, Address(Export)), ReadTextAsync(german, Address(Export)));
            var refusals = await Task.WhenAll(RefusalAsync(turkish), RefusalAsync(german));

            Assert.Contains(TurkishStatus, pages[0], StringComparison.Ordinal);
            Assert.DoesNotContain(TurkishStatus, pages[1], StringComparison.Ordinal);
            Assert.Contains(GermanStatus, pages[1], StringComparison.Ordinal);
            Assert.Contains("Numara;", files[0], StringComparison.Ordinal);
            Assert.Contains("Nummer;", files[1], StringComparison.Ordinal);

            // An error is a code. Each client says it in the language of its reader.
            Assert.Equal(refusals[0], refusals[1]);
        }
    }

    [Fact]
    public async Task MailAndNotificationFollowTheReceiverAndNotWhoCausedThem()
    {
        await SpeakAsync(Organization.AdminEmail, "fr");
        var turkish = await SignInAsync("turkish", Role.Technician);
        var german = await SignInAsync("german", Role.Technician);
        await SpeakAsync(turkish.Email, "tr");
        await SpeakAsync(german.Email, "de");
        await CreateWorkAsync(turkish.Member);
        await CreateWorkAsync(german.Member);

        await DeliverAsync();

        var first = Assert.Single(await mail.WaitAsync(turkish.Email, 1));
        var second = Assert.Single(await mail.WaitAsync(german.Email, 1));
        Assert.Contains("Size bir iş atandı", first.Subject + first.Text, StringComparison.Ordinal);
        Assert.Contains("Ihnen wurde eine Arbeit zugewiesen", second.Subject + second.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Un travail", first.Text + second.Text, StringComparison.Ordinal);

        // The notification in the application is a kind, not a text.
        Assert.Equal("Assigned", await KindAsync(turkish));
        Assert.Equal("Assigned", await KindAsync(german));
    }

    [Theory]
    [InlineData("de", "Bestätigen Sie Ihre Adresse")]
    [InlineData(null, "adresinizi doğrulayın")]
    public async Task ANewPersonIsAnsweredInTheLanguageChosenOnThePage(string? language, string subject)
    {
        await SetOrganizationAsync("tr");
        var email = $"new-{Guid.NewGuid():N}@{Organization.Slug}.test";
        var link = await Admin.PostAsync(
            "join-links", new { Organization.FacilityId, role = "Requester", validDays = 7, maxUses = 10 });
        var code = TextOf(link.Body, "address")!.Split("/join#code=")[1];
        using var guest = Api.CreateBrowser();

        using var asked = await guest.PostAsync("/api/v1/join/account", new { code, email, language });
        await DeliverAsync();
        var proof = Assert.Single(await mail.WaitAsync(email, 1));
        using var filed = await guest.PostAsync("/api/v1/join/request", new JoinApplication(
            proof.ReadLink("/join/request")["code"], "New Person", TestOrganization.Password, language));

        Assert.Contains(subject, proof.Subject, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, filed.StatusCode);
        Assert.Equal(language, await Organization.ExecuteAsync(
            "SELECT locale FROM identity.users WHERE email = $1", email) as string);
        using var refused = await guest.PostAsync("/api/v1/join/account", new { code, email, language = "xx" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task NamesAreSortedTheWayTheLanguageDoesIt()
    {
        foreach (var name in new[] { "Zemin", "Çatı", "Cam", "Dolap", "Islak", "İnşaat" })
        {
            Assert.Equal(HttpStatusCode.Created, (await Admin.PostAsync("work-types", new { name })).Status);
        }

        using var turkish = await SignInAsync("tr");
        using var german = await SignInAsync("de");

        Assert.Equal(["Cam", "Çatı", "Dolap", "Islak", "İnşaat", "Zemin"], await NamesAsync(turkish));
        Assert.Equal(["Cam", "Çatı", "Dolap", "İnşaat", "Islak", "Zemin"], await NamesAsync(german));
    }

    private static async Task<string> ReadTextAsync(BrowserClient browser, string path)
    {
        using var response = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Token);
    }

    private static async Task<string> ReadPdfAsync(BrowserClient browser, string path)
    {
        using var response = await browser.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync(Token));
        return string.Join('\n', document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
    }

    private static async Task<string?> KindAsync(Person person) =>
        TextOf(Assert.Single(ItemsOf(await person.Client.ReadAsync("notifications"))), "kind");

    private async Task<(HttpStatusCode, string?)> RefusalAsync(BrowserClient browser)
    {
        using var response = await browser.GetAsync(Address($"work-orders/{Guid.Empty}"));
        return (response.StatusCode, await BrowserClient.ReadCodeAsync(response));
    }

    private async Task<IEnumerable<string?>> NamesAsync(BrowserClient browser) =>
        ItemsOf(await browser.GetJsonAsync(Address("work-types?pageSize=100")))
            .Select(row => TextOf(row, "name")).Where(name => name is not null);

    private string Address(string path) => $"/api/v1/orgs/{Organization.Id}/{path}";

    /// <summary>A second administrator with this saved language.</summary>
    private async Task<BrowserClient> SignInAsync(string? saved)
    {
        var email = $"{Guid.NewGuid():N}@{Organization.Slug}.test";
        await Organization.AddMemberAsync(email, Role.OrgAdmin);
        await SpeakAsync(email, saved);
        return await Api.SignInAsync(Organization, email);
    }

    private Task<object?> SetOrganizationAsync(string language) => Organization.ExecuteAsync(
        "UPDATE platform.tenants SET default_locale = $1 WHERE id = $2", language, Organization.Id);

    private Task<object?> SpeakAsync(string email, string? language) => Organization.ExecuteAsync(
        "UPDATE identity.users SET locale = NULLIF($1, '') WHERE email = $2", language ?? "", email);

    private async Task DeliverAsync()
    {
        await using var worker = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(Database.WorkerSettings).AddInMemoryCollection(mail.Settings).Build())
            .AddLogging()
            .AddSingleton<TimeProvider>(Api.Clock)
            .AddProteoModules()
            .AddFileStorage()
            .AddOutboxProcessing()
            .BuildServiceProvider(validateScopes: true);
        while (await worker.GetRequiredService<OutboxProcessor>().ProcessBatchAsync(Token) > 0)
        {
        }
    }
}
