using Npgsql;

using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>Asks the database as the API and the worker do, so that a mistake in the application alone changes nothing.</summary>
public sealed class FieldRuleIsolationTests(DatabaseFixture database) : IAsyncLifetime
{
    private TestOrganization own = null!;
    private TestOrganization other = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        own = await TestOrganization.CreateAsync(database);
        other = await TestOrganization.CreateAsync(database);
        await IsolationSeed.FillAsync(own);
        await IsolationSeed.FillAsync(other);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    [Theory]
    [InlineData("UPDATE org.field_rule_versions SET definition = '[]'")]
    [InlineData("DELETE FROM org.field_rule_versions")]
    [InlineData("DELETE FROM org.field_rule_sets")]
    [InlineData("UPDATE org.field_proofs SET recorded_by = gen_random_uuid()")]
    [InlineData("DELETE FROM org.field_proofs")]
    [InlineData("UPDATE org.place_checks SET outcome = 'Inside'")]
    [InlineData("UPDATE org.place_checks SET keep_until = '2100-01-01Z'")]
    [InlineData("UPDATE org.place_checks SET target_id = gen_random_uuid()")]
    [InlineData("DELETE FROM org.place_checks")]
    [InlineData("UPDATE org.place_centers SET facility_id = NULL")]
    [InlineData("UPDATE org.field_rule_releases SET granted_by = gen_random_uuid()")]
    [InlineData("DELETE FROM org.field_rule_releases")]
    [InlineData("DELETE FROM org.threshold_follow_ups")]
    [InlineData("UPDATE org.threshold_follow_ups SET finding_id = NULL, facility_id = NULL")]
    [InlineData(
        "INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, created_at) "
        + "SELECT tenant_id, gen_random_uuid(), work_order_id, gen_random_uuid(), proof_id, now() FROM org.threshold_follow_ups")]
    public async Task TheApiCannotRewriteWhatWasDecided(string sql) => await RefuseAsync(database.ApiConnection, sql);

    [Theory]
    [InlineData("SELECT definition FROM org.field_rule_versions")]
    [InlineData("SELECT draft FROM org.field_rule_sets")]
    [InlineData("SELECT value FROM org.field_proofs")]
    [InlineData("SELECT distance_meters FROM org.place_checks")]
    [InlineData("SELECT latitude FROM org.place_centers")]
    [InlineData("SELECT reason FROM org.field_rule_releases")]
    [InlineData("SELECT id FROM org.threshold_follow_ups")]
    [InlineData("UPDATE org.place_checks SET is_accepted = true")]
    public async Task TheWorkerReachesOnlyWhatItCleansUp(string sql) => await RefuseAsync(database.WorkerConnection, sql);

    [Theory]
    [InlineData("UPDATE org.field_proofs SET file_id = NULL", "org.field_proofs WHERE tenant_id = $1 AND file_id IS NOT NULL")]
    [InlineData(
        "UPDATE org.place_checks SET measured_at = NULL, accuracy_meters = NULL, distance_meters = NULL",
        "org.place_checks WHERE tenant_id = $1 AND measured_at IS NOT NULL")]
    public async Task TheWorkerCleansUpInsideOneOrganization(string sql, string untouched)
    {
        Assert.Equal(1, await RunAsync(database.WorkerConnection, sql));

        Assert.Equal(0L, await own.ExecuteAsync($"SELECT count(*) FROM {untouched}", own.Id));
        Assert.Equal(1L, await other.ExecuteAsync($"SELECT count(*) FROM {untouched}", other.Id));
    }

    [Theory]
    [InlineData(
        "INSERT INTO org.field_rule_versions (tenant_id, id, work_type_id, number, definition, published_at, published_by) "
        + "SELECT tenant_id, gen_random_uuid(), $1, 2, '[]', now(), published_by FROM org.field_rule_versions",
        "work_type_id FROM org.field_rule_versions")]
    [InlineData("UPDATE org.work_orders SET field_rule_version_id = $1", "id FROM org.field_rule_versions")]
    [InlineData(
        "INSERT INTO org.field_rule_releases (tenant_id, id, work_order_id, field_rule_version_id, condition_id, reason, "
        + "granted_by, granted_at) SELECT tenant_id, gen_random_uuid(), $1, field_rule_version_id, gen_random_uuid(), 'R', "
        + "granted_by, now() FROM org.field_rule_releases",
        "work_order_id FROM org.field_rule_releases")]
    [InlineData(
        "INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, finding_id, "
        + "facility_id, created_at) SELECT known.tenant_id, gen_random_uuid(), known.work_order_id, gen_random_uuid(), $1, f.id, "
        + "f.facility_id, now() FROM org.threshold_follow_ups known, org.findings f",
        "proof_id FROM org.threshold_follow_ups")]
    public async Task ARowNamesOnlyRecordsOfItsOwnOrganization(string sql, string find)
    {
        var foreign = (Guid)(await other.ExecuteAsync($"SELECT {find} WHERE tenant_id = $1", other.Id))!;

        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, sql, foreign));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refusal.SqlState);
    }

    [Theory]
    [InlineData("INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, finding_id, "
        + "facility_id, created_at) SELECT known.tenant_id, gen_random_uuid(), known.work_order_id, known.condition_id, known.proof_id, "
        + "f.id, f.facility_id, now() FROM org.threshold_follow_ups known, org.findings f")]
    [InlineData("INSERT INTO org.threshold_follow_ups (tenant_id, id, work_order_id, condition_id, proof_id, finding_id, "
        + "facility_id, created_at) SELECT known.tenant_id, gen_random_uuid(), known.work_order_id, gen_random_uuid(), "
        + "known.proof_id, f.id, f.facility_id, now() FROM org.threshold_follow_ups known, org.findings f, generate_series(1, 2)")]
    [InlineData("INSERT INTO org.place_centers (tenant_id, id, facility_id, latitude, longitude, version) "
        + "SELECT tenant_id, gen_random_uuid(), facility_id, 0, 0, 1 FROM org.place_centers")]
    public async Task ThereIsOnlyOne(string sql)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(database.ApiConnection, sql));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refusal.SqlState);
    }

    private async Task RefuseAsync(string role, string sql)
    {
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => RunAsync(role, sql));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refusal.SqlState);
    }

    /// <summary>Runs a statement for the own organization with the given role.</summary>
    private async Task<int> RunAsync(string role, string sql, params object[] values)
    {
        await using var connection = await DatabaseFixture.OpenAsync(role);
        await using var transaction = await connection.BeginTransactionAsync(Token);
        await using var tenant = new NpgsqlCommand("SELECT set_config('app.tenant_id', $1, true)", connection);
        tenant.Parameters.AddWithValue(own.Id.ToString());
        await tenant.ExecuteNonQueryAsync(Token);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        var changed = await command.ExecuteNonQueryAsync(Token);
        await transaction.CommitAsync(Token);
        return changed;
    }
}
