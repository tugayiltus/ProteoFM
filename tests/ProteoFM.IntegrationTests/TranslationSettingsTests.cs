using System.Net;
using System.Text;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>How an organization decides about translation, and what never leaves the settings (ADR-0070).</summary>
[Collection(nameof(RunsAlone))]
public sealed class TranslationSettingsTests(DatabaseFixture database, MailFixture mail)
    : TranslationTestBase(database, mail), IClassFixture<MailFixture>
{
    private const string Key = "a-very-private-access-key";

    [Fact]
    public async Task NothingIsTranslatedUntilTheOrganizationWantsIt()
    {
        var settings = await Admin.ReadAsync(SettingsPath);
        Assert.False(settings.GetProperty("isOn").GetBoolean());
        Assert.False(settings.GetProperty("sendsSensitive").GetBoolean());
        Assert.Equal(0, settings.GetProperty("version").GetInt32());

        var item = await ReadOneAsync(Admin, "Work", await CreateWorkAsync());
        await DeliverAsync();

        Assert.Equal("Original", State(item));
        Assert.Equal("Pump leaks", Field(item, "original", "title"));
        Assert.Equal(0, await CountAsync());
        Assert.Empty(Provider.Calls);
    }

    [Fact]
    public async Task TheKeyIsEncryptedAndNeverComesBack()
    {
        var saved = await TurnOnAsync(("key", Key));

        Assert.True(saved.Body.GetProperty("hasKey").GetBoolean());
        Assert.DoesNotContain(Key, saved.Body.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Key, (await Admin.ReadAsync(SettingsPath)).ToString(), StringComparison.Ordinal);
        var stored = (byte[])(await Organization.ExecuteAsync(
            "SELECT protected_key FROM org.translation_settings WHERE tenant_id = $1", Organization.Id))!;
        Assert.DoesNotContain(Key, Encoding.UTF8.GetString(stored), StringComparison.Ordinal);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND details::text LIKE '%' || $2 || '%'",
            Organization.Id, Key));
    }

    [Fact]
    public async Task AKeyDoesNotMoveToAnotherAddress()
    {
        await TurnOnAsync(("key", Key));

        Assert.True((await TurnOnAsync(("needsReview", true))).Body.GetProperty("hasKey").GetBoolean());
        Assert.False((await TurnOnAsync(("address", $"https://{Host}/other"))).Body.GetProperty("hasKey").GetBoolean());
    }

    [Theory]
    [InlineData("https://elsewhere.example.test", "destination_not_approved")]
    [InlineData("https://translate.example.test:8443", "destination_not_approved")]
    [InlineData("http://translate.example.test", "invalid")]
    [InlineData("https://user@translate.example.test", "invalid")]
    [InlineData("https://translate.example.test/?a=b", "invalid")]
    [InlineData("translate", "invalid")]
    [InlineData(null, "required")]
    public async Task TheAddressPassesTheGuardForOutboundCalls(string? address, string problem)
    {
        var refused = await Admin.PutAsync(SettingsPath, Change(0, ("address", address)));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Contains(problem, refused.Body.GetProperty("errors").GetProperty("address").ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLanguagesHaveToBeKnownAndDifferent()
    {
        foreach (var targets in new[] { ["tr"], ["xx"], ["en", "en"], Array.Empty<string>() })
        {
            Assert.Equal(
                HttpStatusCode.BadRequest,
                (await Admin.PutAsync(SettingsPath, Change(0, ("targetLanguages", targets)))).Status);
        }
    }

    [Fact]
    public async Task AnOldVersionChangesNothing()
    {
        await TurnOnAsync();

        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"), (await Admin.PutAsync(SettingsPath, Change(0))).Refusal);
    }

    [Fact]
    public async Task OnlyWhoManagesTheOrganizationSeesAndChangesThem()
    {
        var planner = (await SignInAsync("planner", Role.Planner)).Client;

        Assert.Equal(Forbidden, (await planner.PutAsync(SettingsPath, Change(0))).Refusal);
        Assert.Equal(Forbidden, (await planner.PostAsync(GlossaryPath, new { number = 0, terms = Array.Empty<object>() })).Refusal);
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync(SettingsPath)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync("translations/review")).Status);
    }

    [Fact]
    public async Task APublishedGlossaryVersionStays()
    {
        Assert.Equal(1, (await PublishAsync(0, "vana", "valve")).Body.GetProperty("number").GetInt32());
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), (await PublishAsync(0, "vana", "tap")).Refusal);
        Assert.Equal(2, (await PublishAsync(1, "vana", "tap")).Body.GetProperty("number").GetInt32());

        Assert.Equal(2, (await Admin.ReadAsync(GlossaryPath)).GetProperty("number").GetInt32());
        Assert.Contains("valve", (string)(await Organization.ExecuteAsync(
            "SELECT terms::text FROM org.translation_glossaries WHERE tenant_id = $1 AND number = 1", Organization.Id))!,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWordStandsOnceInAGlossary() => Assert.Equal(
        HttpStatusCode.BadRequest,
        (await Admin.PostAsync(GlossaryPath, new
        {
            number = 0,
            terms = new[] { Term("vana", "valve"), Term(" Vana ", "tap") },
        })).Status);

    private static object Term(string term, string english) =>
        new { term, texts = new Dictionary<string, string> { ["en"] = english } };

    private Task<Answer> PublishAsync(int number, string term, string english) =>
        Admin.PostAsync(GlossaryPath, new { number, terms = new[] { Term(term, english) } });
}
