using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the role of the API and of the worker, past every rule of the application.</summary>
public sealed class MessageIsolationTests(DatabaseFixture database) : MessagingTestBase(database)
{
    private static readonly string[] Tables =
        ["org.conversations", "org.messages", "org.conversation_receipts", "org.presences"];

    private Guid conversation;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        conversation = await OpenAsync(Ada, Ben);
        await WriteAsync(Ada, conversation);
        await Organization.ExecuteAsync(
            "INSERT INTO org.presences (tenant_id, user_id, last_seen_at) "
            + "SELECT tenant_id, user_id, now() FROM identity.memberships WHERE id = $1", Ada.Member);
    }

    [Fact]
    public async Task AnotherOrganizationSeesNothing()
    {
        var other = await TestOrganization.CreateAsync(Database);

        foreach (var table in Tables)
        {
            var sql = $"SELECT count(*) FROM {table}";
            Assert.Equal(1L, await ReadAsync(Database.ApiConnection, Organization.Id, sql));
            Assert.Equal(0L, await ReadAsync(Database.ApiConnection, other.Id, sql));
        }
    }

    [Fact]
    public async Task TheApiOfAnotherOrganizationKnowsNoneOfIt()
    {
        var other = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(other);
        var stranger = new OrganizationClient(browser, other);
        var admin = await stranger.MemberAsync(other.AdminEmail);

        await AssertClosedAsync(new Person(stranger, admin, other.AdminEmail), conversation);
        Assert.Equal(
            HttpStatusCode.BadRequest, (await stranger.PostAsync("conversations", new { personId = Ada.Member })).Status);
        Assert.Empty(ItemsOf(await stranger.ReadAsync("conversations/people")));

        // One person can belong to both. What they have in one place does not show in the other.
        await other.AddMemberAsync(Ada.Email, Role.Technician);
        using var second = await Api.SignInAsync(other, Ada.Email);
        var ada = new OrganizationClient(second, other);
        await AssertClosedAsync(new Person(ada, await stranger.MemberAsync(Ada.Email), Ada.Email), conversation);
    }

    /// <summary>A message is added and stays as it is.</summary>
    [Theory]
    [InlineData("UPDATE org.messages SET text = 'x'")]
    [InlineData("UPDATE org.messages SET author_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.messages")]
    [InlineData("UPDATE org.conversations SET second_membership_id = first_membership_id")]
    [InlineData("DELETE FROM org.conversations")]
    public async Task TheApplicationCannotRewriteTheHistory(string sql)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => ReadAsync(Database.ApiConnection, Organization.Id, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    /// <summary>The worker tells people that there is a message. It never needs to know what it says.</summary>
    [Theory]
    [InlineData("SELECT count(*) FROM org.messages")]
    [InlineData("SELECT count(*) FROM org.presences")]
    public async Task TheWorkerCannotReadMessages(string sql)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(
            () => ReadAsync(Database.WorkerConnection, Organization.Id, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task ASecondMessageWithTheSameNumberIsRefused()
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReadAsync(
            Database.ApiConnection, Organization.Id,
            "INSERT INTO org.messages (tenant_id, id, conversation_id, sequence, author_id, text, mentioned_ids, created_at) "
            + "SELECT tenant_id, gen_random_uuid(), conversation_id, sequence, author_id, 'x', '{}', now() FROM org.messages"));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
    }

    private static async Task<object?> ReadAsync(string login, Guid chosen, string sql)
    {
        await using var connection = await DatabaseFixture.OpenAsync(login);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var choose = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        choose.Parameters.AddWithValue(chosen.ToString());
        await choose.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Token);
    }
}
