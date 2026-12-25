using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

public sealed class PeopleImportTests(DatabaseFixture database) : IAsyncLifetime
{
    private const string People = "email,displayName,facilityCode,role\n";
    private const string InvitationCount = "SELECT count(*) FROM identity.invitations WHERE tenant_id = $1";

    private readonly string keys = Directory.CreateTempSubdirectory("proteofm-keys-").FullName;
    private ApiHost api = null!;
    private TestOrganization organization = null!;
    private ImportClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiHost(database, keys);
        organization = await TestOrganization.CreateAsync(database);
        admin = new ImportClient(await api.SignInAsync(organization), organization);
    }

    public async ValueTask DisposeAsync()
    {
        await api.DisposeAsync();
        Directory.Delete(keys, recursive: true);
    }

    [Fact]
    public async Task PeopleAreInvitedAndNothingMore()
    {
        var known = $"known@{organization.Slug}.test";
        await (await TestOrganization.CreateAsync(database)).AddMemberAsync(known, Role.Planner);

        var applied = await admin.ImportAsync(
            "People", $"{People}{known},Known,HQ,technician\n{Email("chief")},Chief,,OrgAdmin");

        Assert.Equal((2, 0, 0), ImportClient.CountsOf(applied));
        Assert.Equal("chief:OrgAdmin:- known:Technician:HQ", await organization.ExecuteAsync(
            """
            SELECT string_agg(concat_ws(':', split_part(i.email, '@', 1), g.role, coalesce(f.code, '-')), ' ' ORDER BY i.email)
            FROM identity.invitations i JOIN identity.invitation_grants g ON g.invitation_id = i.id
            LEFT JOIN org.facilities f ON f.id = g.facility_id
            WHERE i.tenant_id = $1 AND i.status = 'Pending'
            """, organization.Id));
        Assert.Equal(1L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.memberships WHERE tenant_id = $1", organization.Id));
        Assert.Equal(0L, await organization.ExecuteAsync(
            "SELECT count(*) FROM identity.users WHERE email = $1", Email("chief")));
        Assert.Equal(2L, await organization.ExecuteAsync(
            "SELECT count(*) FROM platform.outbox WHERE tenant_id = $1", organization.Id));
    }

    [Fact]
    public async Task MembersAndInvitedPeopleAreSkipped()
    {
        await organization.AddMemberAsync(Email("member"), Role.Planner);
        await admin.ImportAsync("People", $"{People}{Email("invited")},,HQ,Planner");

        var preview = await admin.PreviewAsync(
            "People",
            $"{People}{Email("MEMBER")},,,OrgAdmin\n{Email("invited")},,HQ,Technician\n{Email("new")},,HQ,Planner");
        var applied = await admin.ApplyAsync(preview);

        Assert.Equal((1, 0, 2), ImportClient.CountsOf(preview));
        Assert.Equal(
            [(1, "email", "invitation.already_member"), (2, "email", "invitation.pending")],
            ImportClient.IssuesOf(preview));
        Assert.Equal(HttpStatusCode.Created, applied.Status);
        Assert.Equal(2L, await organization.ExecuteAsync(InvitationCount, organization.Id));
        Assert.Equal("Planner", await organization.ExecuteAsync(
            """
            SELECT a.role FROM identity.role_assignments a JOIN identity.memberships m ON m.id = a.membership_id
            JOIN identity.users u ON u.id = m.user_id WHERE a.tenant_id = $1 AND u.email = $2
            """, organization.Id, Email("member")));
    }

    [Theory]
    [InlineData("a@example.test,,HQ,Owner", "role", "not_supported")]
    [InlineData("a@example.test,,HQ,0", "role", "not_supported")]
    [InlineData("a@example.test,,HQ,", "role", "required")]
    [InlineData("a@example.test,,HQ,OrgAdmin", "facilityCode", "member.grant_scope")]
    [InlineData("a@example.test,,,Planner", "facilityCode", "required")]
    [InlineData("a@example.test,,SOUTH,Planner", "facilityCode", "import.other_facility")]
    [InlineData("a@example.test,,NOWHERE,Planner", "facilityCode", "import.other_facility")]
    [InlineData("nobody,,HQ,Planner", "email", "not_supported")]
    [InlineData(",Somebody,HQ,Planner", "email", "required")]
    public async Task AFaultyPersonSaysWhy(string row, string column, string code)
    {
        await admin.Records.AddFacilityAsync("SOUTH");

        var preview = await admin.PreviewAsync("People", People + row);

        Assert.Equal([(1, column, code)], ImportClient.IssuesOf(preview));
        Assert.Contains($"\"{code}\"", await admin.ReadTextAsync($"{preview.Id}/errors"), StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.Conflict, "import.has_errors"), (await admin.ApplyAsync(preview)).Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync(InvitationCount, organization.Id));
    }

    [Fact]
    public async Task ASignOfASearchInAnAddressStandsForItself()
    {
        await organization.AddMemberAsync(Email("axb"), Role.Planner);
        await organization.AddMemberAsync(Email("c_d"), Role.Planner);
        await organization.AddMemberAsync(Email("e%f"), Role.Planner);

        // Only the address can find these people now, not the name of their account.
        await organization.ExecuteAsync(
            """
            UPDATE identity.users SET user_name = id::text, normalized_user_name = upper(id::text)
            WHERE email IN ($1, $2)
            """, Email("c_d"), Email("e%f"));

        var preview = await admin.PreviewAsync("People", File("a_b", "a%b", "C_D", "E%F"));

        Assert.Equal((2, 0, 2), ImportClient.CountsOf(preview));
        Assert.Equal(
            [(3, "email", "invitation.already_member"), (4, "email", "invitation.already_member")],
            ImportClient.IssuesOf(preview));
    }

    [Fact]
    public async Task NoMoreOfAPersonIsStoredThanTheConfirmationNeeds()
    {
        const string Stored =
            """
            SELECT string_agg(concat_ws(':', r.position, cell.value), ' ' ORDER BY r.position, cell.value)
            FROM org.import_rows r, jsonb_array_elements(r.data) item, jsonb_each_text(item) cell
            WHERE r.batch_id = $1 AND cell.value NOT IN ('email', 'facilityCode', 'role')
            """;
        await organization.AddMemberAsync(Email("member"), Role.Planner);
        var text = $"{People}{Email("member")},Secret,HQ,Planner\n{Email("new")},Hidden,HQ,Technician";

        var preview = await admin.PreviewAsync("People", text);

        Assert.Equal((1, 0, 1), ImportClient.CountsOf(preview));
        Assert.Equal(
            $"1:{Email("member")} 2:HQ 2:Technician 2:{Email("new")}".Split(' ').Order(StringComparer.Ordinal),
            $"{await organization.ExecuteAsync(Stored, preview.Id)}".Split(' ').Order(StringComparer.Ordinal));
        Assert.Equal(HttpStatusCode.Created, (await admin.ApplyAsync(preview)).Status);
    }

    [Fact]
    public async Task OtherPreviewsOfTheSameContentLoseTheirValues()
    {
        const string Filled =
            "SELECT count(*) FROM org.import_rows WHERE batch_id = $1 AND data::text <> '[]'";
        var other = await TestOrganization.CreateAsync(database);
        var stranger = new ImportClient(await api.SignInAsync(other), other);
        var text = File("one", "two");
        var first = await admin.PreviewAsync("People", text);
        var same = await admin.PreviewAsync("People", text);
        var different = await admin.PreviewAsync("People", File("one"));
        var foreign = await stranger.PreviewAsync("People", text);
        Assert.Equal(2L, await organization.ExecuteAsync(Filled, same.Id));

        var applied = await admin.ApplyAsync(first);

        Assert.Equal(HttpStatusCode.Created, applied.Status);
        Assert.Equal(0L, await organization.ExecuteAsync(Filled, first.Id));
        Assert.Equal(0L, await organization.ExecuteAsync(Filled, same.Id));
        Assert.Equal(1L, await organization.ExecuteAsync(Filled, different.Id));
        Assert.Equal(2L, await organization.ExecuteAsync(Filled, foreign.Id));
        Assert.Equal(applied.Id, (await admin.ApplyAsync(same)).Id);
    }

    [Fact]
    public async Task TheSameAddressTwiceIsAnError()
    {
        var preview = await admin.PreviewAsync(
            "People", $"{People}{Email("one")},,HQ,Planner\n{Email("ONE")},,,OrgAdmin");

        Assert.Equal([(2, "email", "import.duplicate")], ImportClient.IssuesOf(preview));
    }

    [Fact]
    public async Task WhoJoinsMeanwhileIsNotInvited()
    {
        var preview = await admin.PreviewAsync("People", $"{People}{Email("one")},,HQ,Planner");
        await organization.AddMemberAsync(Email("one"), Role.Requester);

        Assert.Equal((HttpStatusCode.Conflict, "import.outdated"), (await admin.ApplyAsync(preview)).Refusal);
        Assert.Equal(0L, await organization.ExecuteAsync(InvitationCount, organization.Id));
    }

    [Fact]
    public async Task AnOrganizationInvitesOnlySoManyPeopleInADay()
    {
        await using var host = new ApiHost(database, keys)
        {
            Settings = new Dictionary<string, string?>
            {
                ["Imports:MostPeopleInDay"] = "3",
                ["Imports:MostPeopleInFile"] = "2",
            },
        };
        var second = Email("second");
        await organization.AddMemberAsync(second, Role.OrgAdmin);
        var client = new ImportClient(await host.SignInAsync(organization), organization);
        var colleague = new ImportClient(await host.SignInAsync(organization, second), organization);
        await client.ImportAsync("People", File("a", "b"));

        // Taking an invitation back returns nothing.
        await organization.ExecuteAsync(
            "UPDATE identity.invitations SET status = 'Revoked', code_hash = NULL WHERE tenant_id = $1", organization.Id);
        var next = await colleague.PreviewAsync("People", File("c", "d"));
        var refused = await colleague.ApplyAsync(next);
        await colleague.ImportAsync("People", File("e"));
        var tooLong = await client.PreviewAsync("People", File("f", "g", "h"));

        Assert.Equal((HttpStatusCode.Conflict, "import.people_quota"), refused.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "import.too_many_rows"), tooLong.Refusal);
        Assert.Equal(3L, await organization.ExecuteAsync(InvitationCount, organization.Id));

        host.Clock.Advance(TimeSpan.FromHours(25));
        var later = new ImportClient(await host.SignInAsync(organization), organization);
        await later.ImportAsync("People", File("c", "d"));
        Assert.Equal(5L, await organization.ExecuteAsync(InvitationCount, organization.Id));
    }

    private string Email(string name) => $"{name}@{organization.Slug}.test";

    private string File(params string[] names) =>
        People + string.Join('\n', names.Select(name => $"{Email(name)},,HQ,Planner"));
}
