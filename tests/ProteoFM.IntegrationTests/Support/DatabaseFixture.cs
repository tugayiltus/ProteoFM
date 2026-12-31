using System.Globalization;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(ProteoFM.IntegrationTests.Support.DatabaseFixture))]

namespace ProteoFM.IntegrationTests.Support;

/// <summary>One empty PostgreSQL server, prepared by the same role script and migrations as an installation.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private const string Image = "postgres:17.12-alpine";
    private const string DatabaseName = "proteofm";
    private const string RoleScript = "10-roles.sh";
    private const int PostgresPort = 5432;
    private static readonly TimeSpan CodePatience = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan CodePollDelay = TimeSpan.FromMilliseconds(50);

    private readonly string ownerPassword = RandomPassword();
    private readonly string apiPassword = RandomPassword();
    private readonly string workerPassword = RandomPassword();
    private readonly PostgreSqlContainer container;
    private readonly KeyCertificate certificate = new();

    public DatabaseFixture()
    {
        container = new PostgreSqlBuilder(Image)
            .WithEnvironment("PROTEOFM_OWNER_PASSWORD", ownerPassword)
            .WithEnvironment("PROTEOFM_API_PASSWORD", apiPassword)
            .WithEnvironment("PROTEOFM_WORKER_PASSWORD", workerPassword)
            .WithResourceMapping(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, RoleScript)),
                new FileInfo($"/docker-entrypoint-initdb.d/{RoleScript}"))
            .Build();
    }

    public string OwnerConnection => ConnectionFor("proteofm_owner", ownerPassword);

    public string ApiConnection => ConnectionFor("proteofm_api", apiPassword);

    public string WorkerConnection => ConnectionFor("proteofm_worker", workerPassword);

    public string SuperuserConnection =>
        ConnectionFor(PostgreSqlBuilder.DefaultUsername, PostgreSqlBuilder.DefaultPassword);

    public Dictionary<string, string?> OwnerSettings => SettingsFor("proteofm_owner", ownerPassword);

    public Dictionary<string, string?> ApiSettings =>
        new(ProcessSettingsFor("proteofm_api", apiPassword).Concat(ImageServer.Unreachable));

    public Dictionary<string, string?> WorkerSettings =>
        new(ProcessSettingsFor("proteofm_worker", workerPassword).Concat(FakeScanner.Unreachable));

    public async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        await using var context = CreateOwnerContext();
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        certificate.Dispose();
        await container.DisposeAsync();
    }

    public ProteoDbContext CreateOwnerContext() =>
        new(ProteoDbContextFactory.CreateOptions(OwnerConnection), new TenantContext());

    public static async Task<NpgsqlConnection> OpenAsync(string connectionString)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    /// <summary>
    /// Waits until the code of a mail counts. The worker sends the mail before its transaction ends, so a test can read the
    /// mail while the hash of the code is not stored for others yet.
    /// </summary>
    public async Task WaitForCodeAsync(string table, string code)
    {
        var cancelled = TestContext.Current.CancellationToken;
        await using var connection = await OpenAsync(SuperuserConnection);
        await using var command = new NpgsqlCommand(
            $"SELECT EXISTS (SELECT 1 FROM {table} WHERE code_hash = sha256(convert_to($1, 'UTF8')))", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = code });
        var deadline = DateTime.UtcNow + CodePatience;
        while (await command.ExecuteScalarAsync(cancelled) is not true)
        {
            Assert.True(DateTime.UtcNow < deadline, $"The code of the mail was never stored in {table}.");
            await Task.Delay(CodePollDelay, cancelled);
        }
    }

    /// <summary>An empty database beside the shared one, for a test that changes the schema.</summary>
    public async Task<(string Owner, string Superuser)> CreateDatabaseAsync()
    {
        var name = $"scratch_{Guid.NewGuid():N}";
        await using var server = await OpenAsync(SuperuserConnection);
        await using var command = new NpgsqlCommand($"CREATE DATABASE {name} OWNER proteofm_owner", server);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        return (Rename(OwnerConnection), Rename(SuperuserConnection));

        // Every connection string has a pool of its own. The pools of many short databases would use up the connections of the server.
        string Rename(string connection) =>
            new NpgsqlConnectionStringBuilder(connection) { Database = name, Pooling = false }.ConnectionString;
    }

    private static string RandomPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

    // The API and the worker do not start without a store, even in a test that has no files.
    private Dictionary<string, string?> ProcessSettingsFor(string user, string password) =>
        new(SettingsFor(user, password).Concat(StorageFixture.Unreachable).Append(certificate.Setting)
            .Append(new("Installation:Development", "true")));

    private Dictionary<string, string?> SettingsFor(string role, string password) => new()
    {
        ["Database:Host"] = container.Hostname,
        ["Database:Port"] = container.GetMappedPublicPort(PostgresPort).ToString(CultureInfo.InvariantCulture),
        ["Database:Name"] = DatabaseName,
        ["Database:User"] = role,
        ["Database:Password"] = password,
    };

    private string ConnectionFor(string role, string password) => new NpgsqlConnectionStringBuilder
    {
        Host = container.Hostname,
        Port = container.GetMappedPublicPort(PostgresPort),
        Database = DatabaseName,
        Username = role,
        Password = password,
    }.ConnectionString;
}
