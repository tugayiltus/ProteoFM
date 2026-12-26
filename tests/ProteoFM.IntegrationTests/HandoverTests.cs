using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class HandoverTests(DatabaseFixture database) : IAsyncLifetime
{
    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private BrowserClient browser = null!;
    private OrganizationClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        browser = await api.SignInAsync(organization);
        admin = new OrganizationClient(browser, organization);
    }

    public async ValueTask DisposeAsync()
    {
        browser.Dispose();
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task TheLastAdministratorGoesOnlyAfterHandingOver()
    {
        var successor = await admin.AddMemberAsync("successor", Role.Planner);
        var self = await admin.MemberAsync(organization.AdminEmail);

        var early = await SwitchOffAsync(self);
        var handed = await HandOverAsync(successor);
        var after = await FindAsync($"successor@{organization.Slug}.test");
        var later = await SwitchOffAsync(self);
        using var signIn = await api.SignInAsync(organization, $"successor@{organization.Slug}.test");
        var members = await new OrganizationClient(signIn, organization).GetAsync("members");

        Assert.Equal((HttpStatusCode.Conflict, "member.last_admin"), early.Refusal);
        Assert.Equal(HttpStatusCode.NoContent, handed.Status);
        Assert.True(after.GetProperty("isEmergencyAdmin").GetBoolean());
        Assert.Equal(["OrgAdmin", "Planner"], after.GetProperty("grants").EnumerateArray()
            .Select(grant => grant.GetProperty("role").GetString()).Order());
        Assert.Equal(HttpStatusCode.OK, later.Status);
        Assert.Equal(HttpStatusCode.OK, members.Status);
        Assert.Equal("1 1", await organization.ExecuteAsync(
            """
            SELECT concat_ws(' ', (SELECT count(*) FROM platform.audit_events WHERE tenant_id = $1
                AND action = 'member.administration_handed_over' AND subject_id = $2),
                (SELECT count(*) FROM platform.outbox WHERE tenant_id = $1 AND type = 'member.administration_received'))
            """, organization.Id, successor));
    }

    [Fact]
    public async Task OnlyAnotherActiveMemberCanFollow()
    {
        var gone = await admin.AddMemberAsync("gone", Role.Planner);
        await organization.DeactivateMemberAsync($"gone@{organization.Slug}.test");
        var other = await TestOrganization.CreateAsync(database);
        var foreign = (Guid)(await other.ExecuteAsync(
            "SELECT id FROM identity.memberships WHERE tenant_id = $1", other.Id))!;
        var self = await admin.MemberAsync(organization.AdminEmail);

        Assert.Equal((HttpStatusCode.Conflict, "member.handover_not_possible"), (await HandOverAsync(self)).Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "member.handover_not_possible"), (await HandOverAsync(gone)).Refusal);
        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (await HandOverAsync(foreign, 1)).Refusal);
    }

    [Fact]
    public async Task AMemberWithoutAPasswordCannotReplaceTheEmergencyAdministrator()
    {
        var federated = await admin.AddMemberAsync("federated", Role.Planner);
        await organization.ExecuteAsync(
            "UPDATE identity.users SET normalized_user_name = NULL, user_name = NULL WHERE email = $1",
            $"federated@{organization.Slug}.test");

        var refused = await HandOverAsync(federated);

        Assert.Equal((HttpStatusCode.Conflict, "member.handover_needs_password"), refused.Refusal);
    }

    [Fact]
    public async Task SomebodyWithoutTheRightCannotHandOver()
    {
        var target = await admin.AddMemberAsync("target", Role.Planner);
        foreach (var role in new[] { Role.FacilityAdmin, Role.Planner, Role.Requester })
        {
            await admin.AddMemberAsync($"{role}", role);
            using var member = await api.SignInAsync(organization, $"{role}@{organization.Slug}.test");
            var refused = await new OrganizationClient(member, organization)
                .PostAsync($"members/{target}/hand-over", new { version = 1 });
            Assert.Equal((HttpStatusCode.Forbidden, "auth.forbidden"), refused.Refusal);
        }
    }

    [Fact]
    public async Task ARepeatAndAnOldVersionChangeNothing()
    {
        var successor = await admin.AddMemberAsync("successor", Role.Planner);
        var key = $"{Guid.NewGuid()}";

        var both = await Task.WhenAll(HandOverAsync(successor, 1, key), HandOverAsync(successor, 1, key));
        var stale = await HandOverAsync(successor, 1);
        var again = await HandOverAsync(successor);

        Assert.Single(both, answer => answer.Status == HttpStatusCode.NoContent);
        Assert.Single(both, answer => answer.Status == HttpStatusCode.Conflict);
        Assert.Equal((HttpStatusCode.Conflict, "version.conflict"), stale.Refusal);
        Assert.Equal((HttpStatusCode.Conflict, "member.already_administrator"), again.Refusal);
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.role_assignments WHERE tenant_id = $1 AND membership_id = $2 "
            + "AND role = 'OrgAdmin'", organization.Id, successor));
    }

    private async Task<JsonElement> FindAsync(string email) => Assert.Single(
        (await admin.ReadAsync($"members?search={Uri.EscapeDataString(email)}")).GetProperty("items").EnumerateArray());

    private async Task<int> VersionAsync(Guid id) => (int)(await organization.ExecuteAsync(
        "SELECT version FROM identity.memberships WHERE id = $1", id))!;

    private async Task<Answer> SwitchOffAsync(Guid id) =>
        await admin.PostAsync($"members/{id}/deactivate", new { version = await VersionAsync(id) });

    private async Task<Answer> HandOverAsync(Guid id, int? version = null, string? key = null) =>
        await admin.PostAsync($"members/{id}/hand-over", new { version = version ?? await VersionAsync(id) }, key);
}
