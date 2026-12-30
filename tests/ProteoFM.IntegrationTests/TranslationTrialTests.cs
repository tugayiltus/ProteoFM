using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// After a trial that leaves people reading only, nobody can turn the translation off any more. So no text leaves then, and
/// what is stored can still be read (ADR-0070).
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class TranslationTrialTests(DatabaseFixture database, MailFixture mail)
    : TranslationTestBase(database, mail), IClassFixture<MailFixture>
{
    private const int Days = 30;

    private static readonly Dictionary<string, string?> ReadOnlyTrial = new()
    {
        ["Trial:Enabled"] = "true",
        ["Trial:Days"] = $"{Days}",
        ["Trial:KeepDataDays"] = "90",
        ["Trial:ContactUrl"] = "https://example.test/contact",
        ["Trial:AtEnd"] = "ReadOnly",
    };

    protected override IReadOnlyDictionary<string, string?> Settings =>
        new Dictionary<string, string?>(base.Settings.Concat(ReadOnlyTrial));

    protected override IReadOnlyDictionary<string, string?> WorkerSettings => ReadOnlyTrial;

    [Fact]
    public async Task AStoredTranslationIsReadAndNothingNewIsRequested()
    {
        await StartAsync();
        var stored = await CreateWorkAsync();
        var other = await CreateWorkAsync();
        Assert.Equal("Machine", State(await TranslateAsync(Admin, "Work", stored)));
        var requests = await RequestsAsync();

        var reader = await PassTheEndAsync();
        var known = await ReadOneAsync(reader, "Work", stored);
        var unknown = await ReadOneAsync(reader, "Work", other);
        await DeliverAsync();

        Assert.Equal("Machine", State(known));
        Assert.StartsWith("In English: ", Field(known, "texts", "title"), StringComparison.Ordinal);
        Assert.Equal("Original", State(unknown));
        Assert.NotNull(Field(unknown, "original", "title"));
        Assert.Equal(1, await CountAsync());
        Assert.Equal(requests, await RequestsAsync());
        Assert.Single(Provider.Calls);
    }

    [Fact]
    public async Task AChangedOriginalIsNotRequestedAgain()
    {
        await StartAsync();
        var work = await CreateWorkAsync();
        await TranslateAsync(Admin, "Work", work);
        var requests = await RequestsAsync();

        var reader = await PassTheEndAsync();
        await Organization.ExecuteAsync("UPDATE org.work_orders SET title = 'Fan is loud' WHERE id = $1", work);
        var item = await ReadOneAsync(reader, "Work", work);

        Assert.Equal(("Original", "Fan is loud"), (State(item), Field(item, "original", "title")));
        Assert.Equal(requests, await RequestsAsync());
    }

    [Fact]
    public async Task RemovedSamplesLeaveNoTranslation()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
        await TurnOnAsync();
        var sample = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.work_orders WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id DESC LIMIT 1",
            Organization.Id))!;
        await ReadAsync(Admin, "Work", sample);
        Assert.Equal(1, await CountAsync());

        Assert.Equal(HttpStatusCode.OK, (await Admin.DeleteAsync("samples")).Status);

        Assert.Equal(0, await CountAsync());
    }

    [Fact]
    public async Task AWaitingRequestIsNotSentUntilTheOperatorLetsTheOrganizationGoOn()
    {
        await StartAsync();
        var work = await CreateWorkAsync();
        Assert.Equal("Waiting", State(await ReadOneAsync(Admin, "Work", work)));

        var reader = await PassTheEndAsync();
        await DeliverAsync();

        Assert.Empty(Provider.Calls);
        Assert.Equal(0, await CountAsync());
        Assert.Equal("Original", State(await ReadOneAsync(reader, "Work", work)));

        Assert.Equal(0, await TrialTestBase.ContinueAsync(Database, Organization.Slug));
        Assert.Equal("Machine", State(await TranslateAsync(reader, "Work", work)));
        Assert.Single(Provider.Calls);
    }

    [Fact]
    public async Task AnAnswerThatComesAfterTheEndIsNotStored()
    {
        await StartAsync();
        var work = await CreateWorkAsync();
        await ReadAsync(Admin, "Work", work);
        Provider.Meanwhile = () =>
        {
            Api.Clock.Advance(TimeSpan.FromDays(Days + 1));
            return Task.CompletedTask;
        };

        await DeliverAsync();

        Assert.Single(Provider.Calls);
        Assert.Equal(0, await CountAsync());
    }

    private async Task StartAsync()
    {
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("trials", new { })).Status);
        await TurnOnAsync();
    }

    /// <summary>The sessions are over by then, so the administrator signs in again.</summary>
    private async Task<OrganizationClient> PassTheEndAsync()
    {
        Api.Clock.Advance(TimeSpan.FromDays(Days + 1));
        return new OrganizationClient(await Api.SignInAsync(Organization), Organization);
    }

    private async Task<int> RequestsAsync() => (int)(await Organization.ExecuteAsync(
        "SELECT count(*)::int FROM platform.outbox WHERE tenant_id = $1 AND type = 'translation.requested'", Organization.Id))!;
}
