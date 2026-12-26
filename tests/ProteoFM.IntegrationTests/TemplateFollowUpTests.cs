using System.Net;
using Npgsql;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The links from a failed field to the template that opens then.</summary>
public sealed class TemplateFollowUpTests(DatabaseFixture database) : ProcedureBindingTestBase(database)
{
    private static readonly (HttpStatusCode, string) Circle = (HttpStatusCode.Conflict, "work_order_template.circle");

    private Guid procedure;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        procedure = await PublishedAsync();
    }

    [Fact]
    public async Task ATemplateKeepsReplacesAndLosesItsLinks()
    {
        var (repair, clean) = (await SaveAsync("Repair"), await SaveAsync("Clean"));
        var check = await SaveAsync("Check", FollowUp(Seal, repair), FollowUp(Noise, clean));

        Assert.Equal(["Clean", "Repair"], await OpenedAsync(check));
        Assert.Equal(HttpStatusCode.OK, (await LinkAsync(check, "Check", FollowUp(Seal, clean))).Status);
        Assert.Equal(["Clean"], await OpenedAsync(check));
        Assert.Equal(HttpStatusCode.OK, (await LinkAsync(check, "Check")).Status);
        Assert.Empty(await OpenedAsync(check));
    }

    [Fact]
    public async Task ALinkNamesAFieldOnceAndAnActiveTemplate()
    {
        var repair = await SaveAsync("Repair");
        var inactive = await SaveAsync("Inactive");
        await Admin.PostAsync($"{Templates}/{inactive}/deactivate", new { version = 1 });

        Answer[] refused =
        [
            await PostAsync(FollowUp(Guid.NewGuid(), repair)),
            await PostAsync(FollowUp(Seal, repair), FollowUp(Seal, repair)),
            await PostAsync(FollowUp(Seal, inactive)),
            await PostAsync(FollowUp(Seal, Guid.NewGuid())),
            await Admin.PostAsync(Templates, Template("Simple", ("followUps", new[] { FollowUp(Seal, repair) }))),
        ];

        Assert.All(refused, answer => Assert.Equal(WrongTarget, answer.Refusal));
        Assert.All(refused, answer => Assert.Equal(["followUps"], answer.Fields));
    }

    /// <summary>A picture explains something, so it cannot fail.</summary>
    [Fact]
    public async Task APictureOpensNothing()
    {
        var picture = Guid.NewGuid();
        await Organization.ExecuteAsync(
            "INSERT INTO org.procedure_versions (tenant_id, id, procedure_id, number, title, description, definition, "
            + "published_at) SELECT $1, gen_random_uuid(), $2, 2, 'P', 'D', format("
            + "'{\"format\":1,\"sections\":[{\"id\":\"%s\",\"title\":\"S\",\"fields\":[{\"type\":\"picture\","
            + "\"id\":\"%s\",\"phase\":\"Work\",\"label\":\"L\",\"fileId\":\"%s\"}]}]}', $3, $3, $3)::jsonb, now()",
            Organization.Id, procedure, picture);

        var refused = await PostAsync(FollowUp(picture, await SaveAsync("Repair")));

        Assert.Equal(WrongTarget, refused.Refusal);
        Assert.Equal(["followUps"], refused.Fields);
    }

    [Fact]
    public async Task TwoTemplatesCannotOpenEachOther()
    {
        var second = await SaveAsync("Second");
        var first = await SaveAsync("First", FollowUp(Seal, second));

        var closed = await LinkAsync(second, "Second", FollowUp(Seal, first));
        var itself = await LinkAsync(second, "Second", FollowUp(Seal, second));

        Assert.Equal(Circle, closed.Refusal);
        Assert.Equal(["followUps"], closed.Fields);
        Assert.Equal(Circle, itself.Refusal);
        Assert.Empty(await OpenedAsync(second));
        Assert.Equal(1, (await Admin.ReadAsync($"{Templates}/{second}")).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task ACircleOverSeveralTemplatesIsRefusedAlsoWhenOneOfThemIsInactive()
    {
        var last = await SaveAsync("Last");
        var third = await SaveAsync("Third", FollowUp(Noise, last));
        var second = await SaveAsync("Second", FollowUp(Seal, third));
        var first = await SaveAsync("First", FollowUp(Seal, second), FollowUp(Noise, last));
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync(
            $"{Templates}/{third}/deactivate", new { version = 1 })).Status);

        Assert.Equal(Circle, (await LinkAsync(last, "Last", FollowUp(Seal, first))).Refusal);
        Assert.Empty(await OpenedAsync(last));
    }

    [Fact]
    public async Task TwoSavesAtTheSameMomentCannotCloseACircleTogether()
    {
        var (first, second) = (await SaveAsync("First"), await SaveAsync("Second"));
        await using var blocker = await DatabaseFixture.OpenAsync(Database.SuperuserConnection);
        await using var transaction = await blocker.BeginTransactionAsync(Token);
        await using (var hold = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended($1, 0))", blocker))
        {
            hold.Parameters.Add(new NpgsqlParameter { Value = $"template-links:{Organization.Id}" });
            await hold.ExecuteNonQueryAsync(Token);
        }

        var saves = new[]
        {
            LinkAsync(first, "First", FollowUp(Seal, second)), LinkAsync(second, "Second", FollowUp(Seal, first)),
        };
        await WaitForBothAsync(blocker);
        Assert.All(saves, save => Assert.False(save.IsCompleted));
        await transaction.CommitAsync(Token);
        var answers = await Task.WhenAll(saves);

        Assert.Single(answers, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(Circle, Assert.Single(answers, answer => answer.Status != HttpStatusCode.OK).Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.work_order_template_follow_ups WHERE tenant_id = $1", Organization.Id));
    }

    /// <summary>Returns when two requests wait for the advisory lock of this connection.</summary>
    private static async Task WaitForBothAsync(NpgsqlConnection blocker)
    {
        await using var waiting = new NpgsqlCommand(
            "SELECT count(*) FROM pg_locks WHERE NOT granted AND locktype = 'advisory' "
            + "AND pg_backend_pid() = ANY(pg_blocking_pids(pid))", blocker);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while ((long)(await waiting.ExecuteScalarAsync(limit.Token))! < 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);
        }
    }

    private async Task<Guid> SaveAsync(string name, params object[] followUps) =>
        (await SaveTemplateAsync(name, ("procedureId", procedure), ("followUps", followUps))).Id;

    private Task<Answer> PostAsync(params object[] followUps) =>
        Admin.PostAsync(Templates, Template("Check", ("procedureId", procedure), ("followUps", followUps)));

    private async Task<Answer> LinkAsync(Guid template, string name, params object[] followUps)
    {
        var version = await Organization.ExecuteAsync(
            "SELECT version FROM org.work_order_templates WHERE id = $1", template);
        return await Admin.PutAsync($"{Templates}/{template}", Template(
            name, ("procedureId", procedure), ("followUps", followUps), ("version", version)));
    }

    private async Task<IEnumerable<string?>> OpenedAsync(Guid template) =>
        (await Admin.ReadAsync($"{Templates}/{template}")).GetProperty("followUps").EnumerateArray()
        .Select(link => TextOf(link, "templateName"));
}
