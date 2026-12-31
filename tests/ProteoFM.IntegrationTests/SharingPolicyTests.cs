using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>The organization decides why, for whom, how often and how long. Until then nothing is collected.</summary>
public sealed class SharingPolicyTests(DatabaseFixture database) : LocationSharingTestBase(database)
{
    [Fact]
    public async Task WithoutADecisionNothingIsCollected()
    {
        var policy = await Admin.ReadAsync(Policy);

        Assert.Equal(0, policy.GetProperty("number").GetInt32());
        Assert.Equal(JsonValueKind.Null, policy.GetProperty("terms").ValueKind);
        Assert.Equal(JsonValueKind.Null, policy.GetProperty("decidedAt").ValueKind);
    }

    [Fact]
    public async Task EveryDecisionGetsTheNextNumberAndTheEarlierOnesStay()
    {
        Assert.Equal(1, await PublishAsync());
        Assert.Equal(2, await PublishAsync(samplingSeconds: 120));

        var withdrawn = await WithdrawAsync();

        Assert.Equal(JsonValueKind.Null, withdrawn.GetProperty("terms").ValueKind);
        Assert.Equal(3, withdrawn.GetProperty("number").GetInt32());
        Assert.Equal(3L, await CountAsync("sharing_policies"));
        Assert.Equal(
            2L,
            await Organization.ExecuteAsync(
                "SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1 AND action = 'sharing_policy.published'",
                Organization.Id));
    }

    [Fact]
    public async Task ADecisionNeedsThePresentOne()
    {
        await PublishAsync();

        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"), (await Admin.PutAsync(Policy, TermsOf(0))).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"), (await Admin.DeleteAsync($"{Policy}?number=0")).Refusal);

        // The same words again are no new decision, so nobody has to agree twice.
        Assert.Equal(1, (await Admin.PutAsync(Policy, TermsOf(1))).Body.GetProperty("number").GetInt32());
    }

    [Theory]
    [InlineData("purpose", " ", 60, 24)]
    [InlineData("samplingSeconds", "Safety", 14, 24)]
    [InlineData("samplingSeconds", "Safety", 901, 24)]
    [InlineData("retentionHours", "Safety", 60, 0)]
    [InlineData("retentionHours", "Safety", 60, 721)]
    public async Task TermsOutsideTheLimitsAreRefused(string field, string purpose, int samplingSeconds, int retentionHours)
    {
        var refused = await Admin.PutAsync(
            Policy, new { number = 0, purpose, audience = "Site", samplingSeconds, retentionHours });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal([field], refused.Fields);
    }

    [Fact]
    public async Task OnlyTheAdministratorOfTheOrganizationDecides()
    {
        var planner = await SignInAsync("plan", Role.Planner);

        Assert.Equal(Forbidden, (await planner.Client.GetAsync(Policy)).Refusal);
        Assert.Equal(Forbidden, (await planner.Client.PutAsync(Policy, TermsOf(0))).Refusal);
        Assert.Equal(Forbidden, (await planner.Client.DeleteAsync($"{Policy}?number=0")).Refusal);
    }
}
