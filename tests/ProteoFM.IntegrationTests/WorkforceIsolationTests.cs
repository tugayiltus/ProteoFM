using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the role of the API, past every rule of the application.</summary>
public sealed class WorkforceIsolationTests(DatabaseFixture database) : PlanningTestBase(database)
{
    private const string SecondBooking =
        "INSERT INTO org.bookings (tenant_id, id, work_order_id, membership_id, starts_at, ends_at, shift_id, shift_on, "
        + "is_automatic, created_at, version) "
        + "SELECT tenant_id, gen_random_uuid(), $2, membership_id, starts_at + interval '30 minutes', "
        + "ends_at + interval '30 minutes', shift_id, shift_on, false, created_at, 1 "
        + "FROM org.bookings WHERE tenant_id = $1";

    private static readonly string[] Tables =
    [
        "org.shifts", "org.shift_members", "org.skills", "org.workforce_profiles", "org.absences", "org.bookings",
        "org.shift_handovers", "org.assignment_policies", "org.assignment_checks", "org.service_zones",
        "org.service_zone_places", "org.service_zone_members", "org.qualifications", "org.leave_requests",
        "org.work_support_requests",
    ];

    [Fact]
    public async Task TheDatabaseRefusesASecondBookingAtTheSameTime()
    {
        await AddDayShiftAsync(Member);
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
        var other = await AddWorkAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(Organization.Id, SecondBooking, other));

        Assert.Equal(PostgresErrorCodes.ExclusionViolation, refused.SqlState);
        Assert.Equal("ex_bookings_one_place_at_a_time", refused.ConstraintName);
        // Time that was given back does not stand in the way.
        await Organization.ExecuteAsync(
            "UPDATE org.bookings SET released_at = now() WHERE tenant_id = $1", Organization.Id);
        Assert.Equal(1, await RunAsync(Organization.Id, SecondBooking, other));
    }

    [Fact]
    public async Task AnotherOrganizationSeesAndWritesNothing()
    {
        await AddDayShiftAsync(Member);
        await QualifyAsync(Member, await AddQualifiedSkillAsync());
        await AddZoneAsync("Site", null, Member);
        await AskForLeaveAsync(Technician, Tomorrow, Tomorrow);
        await BookAsync(await AddWorkAsync(), Member, At(Tomorrow, Noon));
        await SetModeAsync("Proposal");
        await Technician.PostAsync(
            $"work-orders/{await CreateWorkAsync(Member)}/support-requests",
            new { kind = "Support", attempted = "Two seals.", need = "A second person." });
        var other = await TestOrganization.CreateAsync(Database);

        foreach (var table in Tables)
        {
            Assert.Equal(0L, await CountForAsync(other.Id, table));
        }

        foreach (var table in Tables.Except(["org.absences", "org.shift_handovers", "org.assignment_checks"]))
        {
            Assert.Equal(1L, await CountForAsync(Organization.Id, table));
        }

        Assert.Equal(0, await RunAsync(
            other.Id, "UPDATE org.bookings SET released_at = now(), version = version + 1 WHERE tenant_id = $1"));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(
            other.Id,
            "INSERT INTO org.skills (tenant_id, id, name, work_type_ids, needs_qualification, is_active, created_at, version) "
            + "VALUES ($1, gen_random_uuid(), 'X', '{}', false, true, now(), 1)"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    /// <summary>A handover is a record. Only the clearing of personal data takes its words away, and nobody writes the rest again.</summary>
    [Theory]
    [InlineData("UPDATE org.shift_handovers SET created_at = now() WHERE tenant_id = $1")]
    [InlineData("DELETE FROM org.shift_handovers WHERE tenant_id = $1")]
    [InlineData("DELETE FROM org.bookings WHERE tenant_id = $1")]
    [InlineData("UPDATE org.work_support_requests SET membership_id = membership_id WHERE tenant_id = $1")]
    [InlineData("DELETE FROM org.work_support_requests WHERE tenant_id = $1")]
    public async Task RecordsStay(string sql)
    {
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(Organization.Id, sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
    }

    private async Task<long> CountForAsync(Guid chosen, string table)
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await ChooseAsync(connection, chosen);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    /// <summary>Runs one statement about this organization while <paramref name="chosen"/> is chosen, and undoes it.</summary>
    private async Task<int> RunAsync(Guid chosen, string sql, params object[] values)
    {
        await using var connection = await DatabaseFixture.OpenAsync(Database.ApiConnection);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await ChooseAsync(connection, chosen);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(Organization.Id);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteNonQueryAsync(Token);
    }

    private static async Task ChooseAsync(NpgsqlConnection connection, Guid organization)
    {
        await using var choose = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        choose.Parameters.AddWithValue(organization.ToString());
        await choose.ExecuteNonQueryAsync(Token);
    }
}
