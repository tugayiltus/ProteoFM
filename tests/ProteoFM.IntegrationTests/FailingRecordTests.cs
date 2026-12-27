using System.Net;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

/// <summary>A full batch of records that fail each time, all of them due before the only sound one.</summary>
[Collection(nameof(RunsAlone))]
public sealed class FailingRecordTests(DatabaseFixture database) : SlaTestBase(database)
{
    private const int Broken = 100;

    private static readonly string[] Recipients = ["Planner"];

    /// <summary>Stands in the message of each failure and must not reach the log.</summary>
    private const string Person = "mina@example.test";

    /// <summary>Copies the work $1. The time of the copies lies an hour before the one of the original.</summary>
    private const string CopyWork =
        "INSERT INTO org.work_orders SELECT copy.* FROM org.work_orders source CROSS JOIN generate_series(1, $2) number "
        + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object('id', gen_random_uuid(), "
        + "'sequence', source.sequence + number, 'postponed_until', source.postponed_until - interval '1 hour', "
        + "'remind_at', source.remind_at - interval '1 hour')) copy WHERE source.id = $1";

    [Fact]
    public async Task PostponedWorkComesBackBehindWorkThatFails()
    {
        var id = await CreateAsync(Member);
        var postponed = await MoveAsync(
            Admin, id, "postpone", version => new { version, until = Now + TimeSpan.FromHours(1) });
        Assert.Equal(HttpStatusCode.OK, postponed.Status);
        await Organization.ExecuteAsync(CopyWork, id, Broken);
        Api.Clock.Advance(TimeSpan.FromHours(2));

        await PassesAsync(
            "org.work_orders", "id", id, "postponed_until IS NOT NULL", RunDueAsync, "could not be handled");
    }

    [Fact]
    public async Task WorkIsEscalatedBehindWorkThatFails()
    {
        await PublishAsync();
        var rules = await Admin.PostAsync("escalation-rule-sets", new
        {
            facilityId = (Guid?)null,
            levels = new[] { new { percent = 50, recipients = Recipients } },
        });
        Assert.Equal(HttpStatusCode.Created, rules.Status);
        var id = await CreateAsync(Member);
        await Organization.ExecuteAsync(CopyWork, id, Broken);
        await Organization.ExecuteAsync(
            "INSERT INTO org.sla_periods SELECT copy.* FROM org.sla_periods source "
            + "JOIN org.work_orders work ON work.tenant_id = source.tenant_id AND work.id <> source.work_order_id "
            + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object('id', gen_random_uuid(), "
            + "'work_order_id', work.id, 'next_escalation_at', source.next_escalation_at - interval '1 hour')) copy "
            + "WHERE source.work_order_id = $1", id);
        Api.Clock.Advance(TimeSpan.FromHours(3));

        await PassesAsync(
            "org.sla_periods", "work_order_id", id, "escalated_level = 0", RunDueAsync, "could not be handled");
    }

    [Fact]
    public async Task AnOldPreviewEndsBehindPreviewsThatFail()
    {
        using var browser = await Api.SignInAsync(Organization);
        var preview = await new ImportClient(browser, Organization)
            .PreviewAsync("Locations", "code,name,type,parentCode\nA,One,Building,");
        Assert.Equal(HttpStatusCode.Created, preview.Status);
        // Only these previews get old. With a later clock the open previews of all other tests would be due too,
        // and a run ends after a full batch of changes, so it might not reach this one.
        await Organization.ExecuteAsync(
            "UPDATE org.import_batches SET created_at = created_at - interval '25 hours' WHERE id = $1", preview.Id);

        // The number stands in the copy, or the database makes one copy with one id and uses it for every number.
        await Organization.ExecuteAsync(
            "INSERT INTO org.import_batches SELECT copy.* FROM org.import_batches source "
            + "CROSS JOIN generate_series(1, $2) number "
            + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object('id', gen_random_uuid(), "
            + "'created_at', source.created_at - number * interval '1 hour')) copy WHERE source.id = $1", preview.Id, Broken);

        await PassesAsync(
            "org.import_batches", "id", preview.Id, "status = 'Ready'", RunDueAsync, "could not be handled");
    }

    [Fact]
    public async Task AReminderIsSentBehindRemindersThatFail()
    {
        var id = await CreateAsync(Member);
        await Organization.ExecuteAsync("UPDATE org.work_orders SET remind_at = $2 WHERE id = $1", id, Now);
        await Organization.ExecuteAsync(CopyWork, id, Broken);
        Api.Clock.Advance(TimeSpan.FromMinutes(1));

        await PassesAsync(
            "org.work_orders", "id", id, "reminded_at IS NULL",
            worker => worker.GetRequiredService<ReminderSweep>().RunAsync(Token), "could not be sent");
    }

    [Fact]
    public async Task AFindingIsRemindedBehindFindingsThatFail()
    {
        var created = await Admin.PostAsync(
            "findings", new { title = "The door sticks.", severity = "Medium", locationId = Organization.FacilityId });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        var assigned = await Admin.PostAsync(
            $"findings/{created.Id}/assign",
            new { version = 1, severity = "Medium", responsibleId = Member, dueAt = Now + TimeSpan.FromDays(3) });
        Assert.Equal(HttpStatusCode.OK, assigned.Status);
        await Organization.ExecuteAsync(
            "INSERT INTO org.findings SELECT copy.* FROM org.findings source CROSS JOIN generate_series(1, $2) number "
            + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object('id', gen_random_uuid(), "
            + "'next_notice_at', source.next_notice_at - number * interval '1 second')) copy WHERE source.id = $1",
            created.Id, Broken);
        Api.Clock.Advance(TimeSpan.FromHours(49));

        await PassesAsync(
            "org.findings", "id", created.Id, "notices_sent = 0",
            worker => worker.GetRequiredService<FindingSweep>().RunAsync(Token), "could not be sent");
    }

    [Fact]
    public async Task AStoreIsComparedBehindStoresThatFail()
    {
        // Stock of the other tests may be due too, and a run ends after a full batch of changes.
        await Organization.ExecuteAsync("UPDATE org.stock_balances SET check_due_at = NULL WHERE check_due_at IS NOT NULL");
        var part = await Admin.PostAsync("parts", new { sku = "SEAL", name = "Shaft seal", unit = "Piece" });
        Assert.Equal(HttpStatusCode.Created, part.Status);
        var partId = part.Body.GetProperty("part").GetProperty("id").GetGuid();
        var store = await Admin.PostAsync(
            "warehouses", new { facilityId = Organization.FacilityId, code = "MAIN", name = "Main store" });
        Assert.Equal(HttpStatusCode.Created, store.Status);
        var bin = await Admin.PostAsync($"warehouses/{store.Id}/bins", new { code = "A-01" });
        Assert.Equal(HttpStatusCode.Created, bin.Status);
        var received = await Admin.PostAsync("stock/receive", new { partId, binId = bin.Id, quantity = 4 });
        Assert.Equal(HttpStatusCode.OK, received.Status);
        var id = (Guid)(await Organization.ExecuteAsync(
            "SELECT id FROM org.stock_balances WHERE part_id = $1", partId))!;

        // One run compares all bins of a part in a store at once, so each failure needs a part of its own.
        await Organization.ExecuteAsync(
            "INSERT INTO org.parts SELECT copy.* FROM org.parts source CROSS JOIN generate_series(1, $2) number "
            + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object('id', gen_random_uuid(), "
            + "'sku', 'SEAL-' || number, 'normalized_sku', 'SEAL-' || number)) copy WHERE source.id = $1", partId, Broken);
        await Organization.ExecuteAsync(
            "INSERT INTO org.stock_balances SELECT copy.* FROM org.stock_balances source "
            + "JOIN org.parts part ON part.tenant_id = source.tenant_id AND part.id <> source.part_id "
            + "CROSS JOIN LATERAL jsonb_populate_record(source, jsonb_build_object('id', gen_random_uuid(), "
            + "'part_id', part.id, 'check_due_at', source.check_due_at - interval '1 hour')) copy WHERE source.id = $1", id);

        await PassesAsync(
            "org.stock_balances", "id", id, "check_due_at IS NOT NULL",
            worker => worker.GetRequiredService<StockSweep>().RunAsync(Token), "could not be compared");
    }

    private static Task RunDueAsync(IServiceProvider worker) => worker.GetRequiredService<DueSweep>().RunAsync(Token);

    /// <summary>One run handles the sound record and logs each other one. The next run handles those too.</summary>
    /// <param name="table">Holds the records.</param>
    /// <param name="key">The column with the id that stands in the log.</param>
    /// <param name="sound">The only record that can be changed.</param>
    /// <param name="due">Is true for a record until the worker has handled it.</param>
    /// <param name="run">Runs the worker once.</param>
    /// <param name="failure">Stands in the line of a failure.</param>
    private async Task PassesAsync(
        string table, string key, Guid sound, string due, Func<IServiceProvider, Task> run, string failure)
    {
        var open = $"SELECT coalesce(array_agg({key}), '{{}}') FROM {table} WHERE tenant_id = $1 AND {due}";
        var rule = $"refuse_{Guid.NewGuid():N}";
        await Organization.ExecuteAsync(
            $"""
            CREATE FUNCTION platform.{rule}() RETURNS trigger LANGUAGE plpgsql AS
                $$ BEGIN RAISE EXCEPTION 'refused for {Person}'; END $$;
            CREATE TRIGGER {rule} BEFORE UPDATE ON {table} FOR EACH ROW
                WHEN (OLD.tenant_id = '{Organization.Id}' AND OLD.{key} <> '{sound}') EXECUTE FUNCTION platform.{rule}();
            """);
        IReadOnlyCollection<string> lines;
        Guid[] left;
        try
        {
            lines = await SweepAsync(run);
            left = (Guid[])(await Organization.ExecuteAsync(open, Organization.Id))!;
        }
        finally
        {
            await Organization.ExecuteAsync($"DROP FUNCTION platform.{rule}() CASCADE");
        }

        var failures = lines.Where(line => line.Contains(failure, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(failures, line => line.Contains($"{sound}", StringComparison.Ordinal));
        Assert.Equal(Broken, left.Length);
        Assert.DoesNotContain(sound, left);
        Assert.All(left, id => Assert.Single(failures, line => line.Contains($"{id}", StringComparison.Ordinal)));
        Assert.DoesNotContain(failures, line => line.Contains(Person, StringComparison.Ordinal));

        await SweepAsync(run);

        Assert.Empty((Guid[])(await Organization.ExecuteAsync(open, Organization.Id))!);
    }
}
