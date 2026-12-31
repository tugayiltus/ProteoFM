using System.Net;
using System.Text;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>How an organization decides about its assistants, and what never leaves the settings (ADR-0080).</summary>
[Collection(nameof(RunsAlone))]
public sealed class AssistanceSettingsTests(DatabaseFixture database, MailFixture mail)
    : AssistanceTestBase(database, mail), IClassFixture<MailFixture>
{
    private const string Key = "a-very-private-access-key";

    [Fact]
    public async Task BothAreOffUntilTheOrganizationDecides()
    {
        var settings = await Admin.ReadAsync(SettingsPath);

        Assert.False(settings.GetProperty("transcription").GetProperty("isOn").GetBoolean());
        Assert.False(settings.GetProperty("drafting").GetProperty("isOn").GetBoolean());
        Assert.False(settings.GetProperty("sendsSensitive").GetBoolean());
        Assert.Equal(0, settings.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task EachIsADecisionOfItsOwn()
    {
        var saved = await TurnOnAsync(("transcription", Server(isOn: false, address: null)));

        Assert.False(saved.Body.GetProperty("transcription").GetProperty("isOn").GetBoolean());
        Assert.True(saved.Body.GetProperty("drafting").GetProperty("isOn").GetBoolean());
    }

    [Fact]
    public async Task ExplanationsAreASwitchOfTheirOwnAndNeedTheServerForDrafts()
    {
        Assert.False((await TurnOnAsync()).Body.GetProperty("explains").GetBoolean());
        Assert.True((await TurnOnAsync(("explains", true))).Body.GetProperty("explains").GetBoolean());
        Assert.True((await TurnOnAsync()).Body.GetProperty("explains").GetBoolean());

        var version = (await Admin.ReadAsync(SettingsPath)).GetProperty("version").GetInt32();
        var refused = await Admin.PutAsync(SettingsPath, Change(version, ("drafting", Server(isOn: false, address: null))));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal(
            "required", refused.Body.GetProperty("errors").GetProperty("drafting.address")[0].GetString());
    }

    [Fact]
    public async Task StepsFromManualsAreADecisionOfTheirOwnAndNeedTheServerForDrafts()
    {
        var refused = await Admin.PutAsync(
            SettingsPath, Change(0, ("suggestsSteps", true), ("drafting", Server(isOn: false, address: null))));
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(["drafting.address"], refused.Fields);

        Assert.False((await TurnOnAsync()).Body.GetProperty("suggestsSteps").GetBoolean());
        var on = await TurnOnAsync(("suggestsSteps", true), ("drafting", Server(isOn: false)));
        Assert.True(on.Body.GetProperty("suggestsSteps").GetBoolean());

        // Whoever knows nothing of the switch does not turn it off or on.
        Assert.True((await TurnOnAsync()).Body.GetProperty("suggestsSteps").GetBoolean());
        Assert.False((await TurnOnAsync(("suggestsSteps", false))).Body.GetProperty("suggestsSteps").GetBoolean());
    }

    [Fact]
    public async Task AKeyIsEncryptedAndNeverComesBack()
    {
        var saved = await TurnOnAsync(("drafting", Server(key: Key)));

        Assert.Equal((false, true), HasKeys(saved.Body));
        Assert.DoesNotContain(Key, saved.Body.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Key, (await Admin.ReadAsync(SettingsPath)).ToString(), StringComparison.Ordinal);
        var stored = (byte[])(await Organization.ExecuteAsync(
            "SELECT drafting_key FROM org.assistance_settings WHERE tenant_id = $1", Organization.Id))!;
        Assert.DoesNotContain(Key, Encoding.UTF8.GetString(stored), StringComparison.Ordinal);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND details::text LIKE '%' || $2 || '%'",
            Organization.Id, Key));
    }

    [Fact]
    public async Task AKeyDoesNotMoveToAnotherAddress()
    {
        await TurnOnAsync(("transcription", Server(key: Key)), ("drafting", Server(key: Key)));

        Assert.Equal((true, true), HasKeys((await TurnOnAsync(("sendsSensitive", true))).Body));
        Assert.Equal(
            (true, false), HasKeys((await TurnOnAsync(("drafting", Server(address: $"https://{Host}/other")))).Body));
    }

    [Theory]
    [InlineData("https://elsewhere.example.test", "destination_not_approved")]
    [InlineData("http://assistant.example.test", "invalid")]
    [InlineData("https://user@assistant.example.test", "invalid")]
    [InlineData("https://assistant.example.test/?a=b", "invalid")]
    [InlineData("assistant", "invalid")]
    [InlineData(null, "required")]
    public async Task AnAddressPassesTheGuardForOutboundCalls(string? address, string problem)
    {
        foreach (var server in new[] { "transcription", "drafting" })
        {
            var refused = await Admin.PutAsync(SettingsPath, Change(0, (server, Server(address: address))));

            Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
            Assert.Contains(
                problem, refused.Body.GetProperty("errors").GetProperty($"{server}.address").ToString(),
                StringComparison.Ordinal);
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
        Assert.Equal(HttpStatusCode.Forbidden, (await planner.GetAsync(SettingsPath)).Status);
    }

    private static (bool Transcription, bool Drafting) HasKeys(JsonElement settings) => (
        settings.GetProperty("transcription").GetProperty("hasKey").GetBoolean(),
        settings.GetProperty("drafting").GetProperty("hasKey").GetBoolean());
}
