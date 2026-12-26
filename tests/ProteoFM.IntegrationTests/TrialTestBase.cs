using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;

namespace ProteoFM.IntegrationTests;

/// <summary>An installation that offers trials of 30 days.</summary>
public abstract class TrialTestBase(DatabaseFixture database) : WorkOrderTestBase(database)
{
    protected const int Days = 30;
    protected const string Contact = "https://example.test/contact";

    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Trial:Enabled"] = "true",
        ["Trial:Days"] = $"{Days}",
        ["Trial:KeepDataDays"] = "90",
        ["Trial:ContactUrl"] = Contact,
    };

    protected async Task<JsonElement> StartAsync()
    {
        var started = await Admin.PostAsync("trials", new { });
        Assert.Equal(HttpStatusCode.OK, started.Status);
        return started.Body;
    }

    protected async Task<JsonElement> AddSamplesAsync()
    {
        await StartAsync();
        var added = await Admin.PostAsync("samples", new { });
        Assert.True(added.Status == HttpStatusCode.OK, $"{added.Status} {added.Body}");
        return added.Body;
    }

    /// <summary>Moves the clock behind the end. The sessions are over by then, so people sign in again.</summary>
    protected async Task<OrganizationClient> PassTheEndAsync()
    {
        Api.Clock.Advance(TimeSpan.FromDays(Days + 1));
        return new OrganizationClient(await Api.SignInAsync(Organization), Organization);
    }

    protected async Task<int> ContinueAsync(string slug)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Database.OwnerSettings).Build();
        return await MigratorCli.RunAsync(
            ["continue-trial", "--slug", slug], configuration, TextReader.Null, TextWriter.Null, Token);
    }

    protected async Task<long> CountAsync(string table, string condition = "true") => (long)(await Organization.ExecuteAsync(
        $"SELECT count(*) FROM {table} WHERE tenant_id = $1 AND {condition}", Organization.Id))!;
}
