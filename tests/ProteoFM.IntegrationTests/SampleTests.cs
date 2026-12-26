using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

public sealed class SampleTests(DatabaseFixture database) : TrialTestBase(database)
{
    /// <summary>A site, a building, a room, a category, three assets and five pieces of work.</summary>
    private const int AllSamples = 12;

    private static readonly string[] Tables =
        ["org.facilities", "org.locations", "org.asset_categories", "org.assets", "org.work_orders"];

    [Fact]
    public async Task EverySampleIsMarkedAndRealRecordsAreNot()
    {
        await CreateWorkAsync();
        var before = await CountAllAsync("true");

        var added = await AddSamplesAsync();
        var repeated = await Admin.PostAsync("samples", new { });

        Assert.Equal(AllSamples, added.GetProperty("records").GetInt32());
        Assert.Equal(added.GetProperty("id").GetGuid(), repeated.Id);
        Assert.Equal(AllSamples, await CountAllAsync("sample_set_id IS NOT NULL"));
        Assert.Equal(before, await CountAllAsync("sample_set_id IS NULL"));

        // What people add below the sample site later is their own.
        await CreateSampleSiteWorkAsync(added);
        Assert.Equal(AllSamples, await CountAllAsync("sample_set_id IS NOT NULL"));
    }

    [Fact]
    public async Task TwoRequestsAtOnceAddOneSet()
    {
        await StartAsync();
        var second = new OrganizationClient(await Api.SignInAsync(Organization), Organization);
        await using var held = await HeldOrganization.HoldAsync(Database, Organization);

        var requests = new[] { Admin.PostAsync("samples", new { }), second.PostAsync("samples", new { }) };
        await held.CommitWhenBlockedAsync();
        var answers = await Task.WhenAll(requests);

        Assert.Single(answers.Select(answer => answer.Id).Distinct());
        Assert.Equal(AllSamples, await CountAllAsync("sample_set_id IS NOT NULL"));
    }

    [Fact]
    public async Task TheRemovalLeavesRealWorkAlone()
    {
        var work = await CreateWorkAsync();
        await CommentAsync(Admin, work);
        var before = await RealWorkAsync();
        await AddSamplesAsync();
        await Organization.ExecuteAsync(
            """
            INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at)
            SELECT $1, gen_random_uuid(), id, gen_random_uuid(), 'Timer', now() FROM org.work_orders WHERE tenant_id = $1
            """,
            Organization.Id);

        var removed = await Admin.DeleteAsync("samples");

        Assert.Equal(AllSamples, removed.Body.GetProperty("removed").GetInt32());
        Assert.Empty(removed.Body.GetProperty("kept").EnumerateArray());
        Assert.Equal(before, await RealWorkAsync());
        Assert.Equal(1, await CountAsync("org.time_entries"));
        Assert.Equal(0, await CountAllAsync("sample_set_id IS NOT NULL"));
        Assert.Equal(0, await CountAsync("identity.sample_sets"));
        Assert.Equal(0, (await Admin.DeleteAsync("samples")).Body.GetProperty("removed").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await Admin.PostAsync("samples", new { })).Status);
    }

    [Fact]
    public async Task ASampleThatRealWorkRefersToStays()
    {
        var added = await AddSamplesAsync();
        var work = await CreateSampleSiteWorkAsync(added);

        for (var time = 0; time < 2; time++)
        {
            var kept = (await Admin.DeleteAsync("samples")).Body.GetProperty("kept").EnumerateArray()
                .Select(item => TextOf(item, "kind")).Order(StringComparer.Ordinal);
            Assert.Equal(["Asset", "AssetCategory", "Facility", "Location", "Location"], kept);
        }

        var present = await Admin.ReadAsync($"work-orders/{work}");
        Assert.Equal("Real work", TextOf(present, "title"));
        Assert.Equal(1, await CountAsync("org.work_orders"));
        var samples = (await Admin.ReadAsync("entitlement")).GetProperty("administration").GetProperty("samples");
        Assert.Equal(5, samples.GetProperty("records").GetInt32());
    }

    [Fact]
    public async Task ASampleWithACommentStays()
    {
        await AddSamplesAsync();
        var sample = await SampleWorkAsync();
        Assert.Equal(HttpStatusCode.Created, (await CommentAsync(Admin, sample)).Status);

        var kept = (await Admin.DeleteAsync("samples")).Body.GetProperty("kept").EnumerateArray()
            .Where(item => TextOf(item, "kind") == "WorkOrder");

        Assert.Equal(sample, Assert.Single(kept).GetProperty("id").GetGuid());
        Assert.Equal(1, await CountAsync("org.work_order_comments"));
    }

    [Fact]
    public async Task AFindingAboutASampleMakesNoWorkAndKeepsTheSample()
    {
        await AddSamplesAsync();
        var sample = await SampleWorkAsync();
        var works = await CountAsync("org.work_orders");
        var finding = await Admin.PostAsync("findings", new { title = "It leaks.", severity = "Low", workOrderId = sample });
        Assert.Equal(HttpStatusCode.Created, finding.Status);

        var refused = await Admin.PostAsync($"findings/{finding.Id}/create-order", new { });
        Assert.Equal((HttpStatusCode.Conflict, "sample.not_allowed"), refused.Refusal);
        Assert.Equal(works, await CountAsync("org.work_orders"));

        var kept = (await Admin.DeleteAsync("samples")).Body.GetProperty("kept").EnumerateArray()
            .Where(item => TextOf(item, "kind") == "WorkOrder");
        Assert.Equal(sample, Assert.Single(kept).GetProperty("id").GetGuid());
        Assert.Equal(1, await CountAsync("org.findings"));
    }

    [Fact]
    public async Task ASampleLocationWithALabelStays()
    {
        var added = await AddSamplesAsync();
        var building = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.locations WHERE tenant_id = $1 AND sample_set_id IS NOT NULL AND kind = 'Building'",
            Organization.Id))!;
        var label = await Admin.PostAsync($"locations/{building}/labels", new { });
        Assert.Equal(HttpStatusCode.Created, label.Status);

        var removal = (await Admin.DeleteAsync("samples")).Body;

        // The site stays too, because the building is in it. The room below the building has no label and is gone.
        Assert.Equal(AllSamples - 2, removal.GetProperty("removed").GetInt32());
        Assert.Equal(
            [("Location", building), ("Facility", added.GetProperty("facilityId").GetGuid())],
            removal.GetProperty("kept").EnumerateArray()
                .Select(item => (TextOf(item, "kind"), item.GetProperty("id").GetGuid())));
        var present = await Admin.ReadAsync($"locations/{building}");
        Assert.True(present.GetProperty("isSample").GetBoolean());
        Assert.Equal(label.Id, (await Admin.ReadAsync($"locations/{building}/labels/current")).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task TheAnswerCountsTheSamplesWithRecordedTime()
    {
        var real = await CreateWorkAsync();
        var added = await AddSamplesAsync();
        var sample = await SampleWorkAsync();
        foreach (var work in new[] { real, sample, sample })
        {
            await Organization.ExecuteAsync(
                """
                INSERT INTO org.time_entries (tenant_id, id, work_order_id, user_id, kind, started_at)
                VALUES ($1, gen_random_uuid(), $2, gen_random_uuid(), 'Timer', now())
                """,
                Organization.Id, work);
        }

        var samples = (await Admin.ReadAsync("entitlement")).GetProperty("administration").GetProperty("samples");
        Assert.Equal(0, added.GetProperty("withRecordedTime").GetInt32());
        Assert.Equal(1, samples.GetProperty("withRecordedTime").GetInt32());
    }

    [Fact]
    public async Task SamplesStandInTheListsButNotInTheFigures()
    {
        await AddSamplesAsync();

        Assert.Equal(5, ItemsOf(await Admin.ReadAsync("work-orders")).Count);
        Assert.Empty(ItemsOf(await Admin.ReadAsync("work-orders?measure=Open")));
        var work = await CreateWorkAsync();
        var counted = Assert.Single(ItemsOf(await Admin.ReadAsync("work-orders?measure=Open")));
        Assert.Equal(work, counted.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task ASampleIsNotSentAndDoesNotRepeat()
    {
        await AddSamplesAsync();
        var sample = await SampleWorkAsync();
        var refused = (HttpStatusCode.Conflict, "sample.not_allowed");

        var sent = await Admin.PostAsync(
            $"work-orders/{sample}/pdf/email",
            new { recipientIds = new[] { await Admin.MemberAsync(Organization.AdminEmail) } });
        var repeated = await Admin.PutAsync(
            $"work-orders/{sample}/recurrence",
            new { version = 0, mode = "Calendar", unit = "Day", every = 1, localMinute = 480 });

        Assert.Equal(refused, sent.Refusal);
        Assert.Equal(refused, repeated.Refusal);
    }

    private async Task<Guid> SampleWorkAsync() => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_orders WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id LIMIT 1",
        Organization.Id))!;

    private async Task<Guid> CreateSampleSiteWorkAsync(JsonElement samples)
    {
        var asset = await Organization.ExecuteAsync(
            "SELECT id FROM org.assets WHERE tenant_id = $1 AND sample_set_id IS NOT NULL ORDER BY id LIMIT 1",
            Organization.Id);
        var created = await Admin.PostAsync("work-orders", new
        {
            facilityId = samples.GetProperty("facilityId").GetGuid(),
            assetId = (Guid)asset!,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Real work",
            description = "At the sample site.",
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    private async Task<long> CountAllAsync(string condition)
    {
        var sum = 0L;
        foreach (var table in Tables)
        {
            sum += await CountAsync(table, condition);
        }

        return sum;
    }

    /// <summary>Everything that the real work consists of, also what no answer shows.</summary>
    private Task<object?> RealWorkAsync() => Organization.ExecuteAsync(
        """
        SELECT string_agg(rows.text, E'\n' ORDER BY rows.text) FROM (
            SELECT w::text AS text FROM org.work_orders w WHERE tenant_id = $1 AND sample_set_id IS NULL
            UNION ALL SELECT c::text FROM org.work_order_comments c WHERE tenant_id = $1
            UNION ALL SELECT f::text FROM org.facilities f WHERE tenant_id = $1 AND sample_set_id IS NULL
            UNION ALL SELECT m::text FROM identity.memberships m WHERE tenant_id = $1) rows
        """,
        Organization.Id);
}
