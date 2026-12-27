using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the role of the API, past every rule of the application.</summary>
public sealed class FieldServiceIsolationTests(DatabaseFixture database) : FieldServiceTestBase(database)
{
    private static readonly string[] Tables = ["org.service_calls", "org.visits", "org.visit_positions"];

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddDayShiftAsync(Member);
        await ArriveAsync(await PlanVisitAsync(await TakeCallAsync(Telephone)), PositionNow());
    }

    [Fact]
    public async Task AnotherOrganizationSeesNothing()
    {
        var other = await TestOrganization.CreateAsync(Database);

        foreach (var table in Tables)
        {
            var sql = $"SELECT count(*) FROM {table}";
            Assert.Equal(1L, await ReadAsync(Organization.Id, sql));
            Assert.Equal(0L, await ReadAsync(other.Id, sql));
        }
    }

    /// <summary>What was recorded stays: where somebody was, who called and which work it was.</summary>
    [Theory]
    [InlineData("UPDATE org.visit_positions SET latitude = 0")]
    [InlineData("UPDATE org.visit_positions SET measured_at = now()")]
    [InlineData("UPDATE org.service_calls SET channel = 'Email'")]
    [InlineData("UPDATE org.service_calls SET work_order_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.service_calls")]
    [InlineData("DELETE FROM org.visits")]
    public async Task TheApplicationCannotRewriteARecord(string sql)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReadAsync(Organization.Id, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    [Fact]
    public async Task ASecondPositionForAnActionIsRefused()
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => ReadAsync(
            Organization.Id,
            "INSERT INTO org.visit_positions (tenant_id, visit_id, step, latitude, longitude, measured_at) "
            + "SELECT tenant_id, visit_id, step, 1, 1, now() FROM org.visit_positions"));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
    }

    [Fact]
    public async Task TheApiOfAnotherOrganizationKnowsNeitherTheCallNorTheVisit()
    {
        var call = WorkOf(Assert.Single(ItemsOf(await Planner.ReadAsync("service-calls"))));
        var visit = Assert.Single(ItemsOf(await Technician.ReadAsync("visits/mine"))).GetProperty("id").GetGuid();
        var other = await TestOrganization.CreateAsync(Database);
        using var browser = await Api.SignInAsync(other);

        foreach (var path in new[] { $"service-calls/{call}", $"visits/{visit}", $"work-orders/{call}/visits" })
        {
            using var answer = await browser.GetAsync($"/api/v1/orgs/{other.Id}/{path}");
            Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        }
    }

    private async Task<object?> ReadAsync(Guid chosen, string sql)
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await ChooseAsync(connection, chosen);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(Token);
    }

    private static async Task ChooseAsync(NpgsqlConnection connection, Guid organization)
    {
        await using var choose = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        choose.Parameters.AddWithValue(organization.ToString());
        await choose.ExecuteNonQueryAsync(Token);
    }
}
