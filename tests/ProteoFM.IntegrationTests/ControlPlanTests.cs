using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>
/// Controls in a period of their own. Runs alone, because the worker takes the plans and events of every organization.
/// </summary>
[Collection(nameof(RunsAlone))]
public sealed class ControlPlanTests(DatabaseFixture database) : MaintenanceTestBase(database)
{
    private const string Controls = "controls";
    private const string NoGuarantee = "compliance.no_guarantee";

    private static readonly (HttpStatusCode, string) NotAllowed = (HttpStatusCode.Forbidden, "auth.forbidden");

    private static readonly (HttpStatusCode, string) WrongTarget =
        (HttpStatusCode.UnprocessableEntity, "control.wrong_target");

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();

        // What other tests left behind is not looked at here.
        await Organization.ExecuteAsync("UPDATE platform.outbox SET processed_at = now() WHERE processed_at IS NULL");
        await Organization.ExecuteAsync(
            "UPDATE org.control_plans SET next_notice_at = NULL WHERE next_notice_at IS NOT NULL");
    }

    [Fact]
    public async Task ClosingMaintenanceNeitherEndsNorMovesAControl()
    {
        var control = await AddAsync(Half(Today.AddDays(90)));
        var maintenance = await PlanAsync(Daily());
        var before = await ReadAsync(control);

        await GoToAsync(At(Today.AddDays(1)));
        await SweepAsync();
        var work = Assert.Single(await WorkOfAsync(maintenance));
        await ActAsync(Technician, work, "start");
        await ActAsync(Technician, work, "submit", version => new { version, solution = "Greased." });
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(Planner, work, "close")).Status);
        await DeliverAsync();

        Assert.Equal(before.GetRawText(), (await ReadAsync(control)).GetRawText());
    }

    [Fact]
    public async Task OnlyAControlThatPassedMovesTheDueDay()
    {
        var due = Today.AddDays(3);
        var id = await AddAsync(Half(due));

        var failed = await RecordAsync(Technician, id, Today, "Failed", "The brake is worn.");
        Assert.Equal(HttpStatusCode.OK, failed.Status);
        Assert.Equal(Text(due), TextOf(failed.Body, "nextDueOn"));
        Assert.Equal("Failed", TextOf(failed.Body, "lastOutcome"));

        var passed = await RecordAsync(Technician, id, Today, "Passed");
        Assert.Equal(Text(Today.AddMonths(6)), TextOf(passed.Body, "nextDueOn"));

        var late = await RecordAsync(Technician, id, Today.AddMonths(-7), "Passed");
        Assert.Equal(Text(Today.AddMonths(6)), TextOf(late.Body, "nextDueOn"));

        var records = ItemsOf(await Planner.ReadAsync($"{Controls}/{id}/records"));
        Assert.Equal(["Passed", "Failed", "Passed"], records.Select(row => TextOf(row, "outcome")));
        Assert.Equal(Text(due), TextOf(records[1], "dueOn"));
        Assert.Equal("The brake is worn.", TextOf(records[1], "note"));
        Assert.Equal(Member, records[1].GetProperty("inspector").GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task EachAnswerSaysThatItIsNoGuarantee()
    {
        var created = await Planner.PostAsync(Controls, new { assetId = Pump, terms = Half(Today) });
        await RecordAsync(Technician, created.Id, Today, "Passed");

        Assert.Equal(NoGuarantee, TextOf(created.Body, "notice"));
        Assert.Equal(NoGuarantee, TextOf(await ReadAsync(created.Id), "notice"));
        Assert.Equal(NoGuarantee, TextOf(Assert.Single(ItemsOf(await Planner.ReadAsync(Controls))), "notice"));
        Assert.Equal(
            NoGuarantee,
            TextOf(Assert.Single(ItemsOf(await Planner.ReadAsync($"{Controls}/{created.Id}/records"))), "notice"));
    }

    [Fact]
    public async Task AControlHasExactlyOneInspector()
    {
        var both = await Planner.PostAsync(
            Controls, new { assetId = Pump, terms = Half(Today) with { OutsideBody = "Lift Inspectors" } });
        Assert.Equal((HttpStatusCode.BadRequest, "control.one_inspector"), (both.Status, CodeOf(both, "inspectorId")));
        var none = await Planner.PostAsync(
            Controls, new { assetId = Pump, terms = Half(Today) with { InspectorId = null } });
        Assert.Equal((HttpStatusCode.BadRequest, "control.one_inspector"), (none.Status, CodeOf(none, "inspectorId")));

        var outside = await AddAsync(Half(Today) with { InspectorId = null, OutsideBody = " Lift Inspectors " });
        var plan = await ReadAsync(outside);
        Assert.Equal("Lift Inspectors", TextOf(plan, "outsideBody"));
        Assert.Equal(JsonValueKind.Null, plan.GetProperty("inspector").ValueKind);
    }

    [Fact]
    public async Task TheInspectorWorksAtTheSiteOfTheAsset()
    {
        var elsewhere = await AddAssetAsync("P-2", await Planner.AddFacilityAsync("OTHER"));

        var answer = await Planner.PostAsync(Controls, new { assetId = elsewhere, terms = Half(Today) });

        Assert.Equal(WrongTarget, answer.Refusal);
        Assert.Equal(["inspectorId"], answer.Fields);
        var outside = await AddAsync(Half(Today) with { InspectorId = null, OutsideBody = "Lift Inspectors" }, elsewhere);
        Assert.Equal(NotFound, (await Technician.GetAsync($"{Controls}/{outside}")).Refusal);
        Assert.Empty(ItemsOf(await Technician.ReadAsync(Controls)));
    }

    [Fact]
    public async Task OnlyTheInspectorOrAManagerRecords()
    {
        var id = await AddAsync(Half(Today));
        var other = await SignInAsync("other", Role.Technician);

        Assert.Equal(NotAllowed, (await RecordAsync(other.Client, id, Today, "Passed")).Refusal);
        Assert.Equal(NotAllowed, (await ChangeControlAsync(Technician, id, Half(Today), isActive: true)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await RecordAsync(Planner, id, Today, "Passed")).Status);
    }

    [Fact]
    public async Task AControlOfTheFutureIsRefused()
    {
        var id = await AddAsync(Half(Today));

        var answer = await RecordAsync(Technician, id, Today.AddDays(2), "Passed");

        Assert.Equal((HttpStatusCode.BadRequest, "control.in_the_future"), (answer.Status, CodeOf(answer, "performedOn")));
    }

    [Fact]
    public async Task APlanOutOfUseKeepsItsRecords()
    {
        var id = await AddAsync(Half(Today));
        await RecordAsync(Technician, id, Today, "Passed");

        var stopped = await ChangeControlAsync(Planner, id, Half(Today), isActive: false);

        Assert.Equal("Inactive", TextOf(stopped.Body, "state"));
        Assert.Equal(
            (HttpStatusCode.Conflict, "control.inactive"), (await RecordAsync(Technician, id, Today, "Passed")).Refusal);
        Assert.Single(ItemsOf(await Planner.ReadAsync($"{Controls}/{id}/records")));
    }

    [Fact]
    public async Task ARepeatedRequestRecordsOnce()
    {
        var id = await AddAsync(Half(Today));
        var body = new { version = 1, performedOn = Text(Today), outcome = "Passed" };
        var key = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.OK, (await Technician.PostAsync($"{Controls}/{id}/records", body, key)).Status);
        Assert.Equal(
            (HttpStatusCode.Conflict, "idempotency.replayed"),
            (await Technician.PostAsync($"{Controls}/{id}/records", body, key)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "version.conflict"),
            (await Technician.PostAsync($"{Controls}/{id}/records", body)).Refusal);
        Assert.Single(ItemsOf(await Planner.ReadAsync($"{Controls}/{id}/records")));
    }

    [Fact]
    public async Task TheListShowsWhatIsLateAndWhatComesSoon()
    {
        var late = await AddAsync(Half(Today.AddDays(-1)));
        var soon = await AddAsync(Half(Today.AddDays(7)));
        var later = await AddAsync(Half(Today.AddDays(8)) with { Type = "SafetyTest" });

        Assert.Equal([late, soon, later], await IdsAsync(string.Empty));
        Assert.Equal([late], await IdsAsync("?state=Overdue"));
        Assert.Equal([soon], await IdsAsync("?state=DueSoon"));
        Assert.Equal([later], await IdsAsync("?state=Planned"));
        Assert.Equal([later], await IdsAsync($"?type=SafetyTest&assetId={Pump}"));
        Assert.Empty(await IdsAsync("?mine=true"));
    }

    [Fact]
    public async Task TheInspectorAndThePlannersAreRemindedOnce()
    {
        var due = Today.AddDays(20);
        var id = await AddAsync(Half(due));
        await RemindAsync();
        await DeliverAsync();
        Assert.Empty(await ToldAsync(Technician));

        await GoToAsync(At(due.AddDays(-7)));
        await Task.WhenAll(RemindAsync(), RemindAsync());
        await RemindAsync();
        await DeliverAsync();

        var told = Assert.Single(await ToldAsync(Technician));
        Assert.Equal(id, told.GetProperty("controlPlanId").GetGuid());
        Assert.Equal("Look at the brake", TextOf(told, "title"));
        Assert.Single(await ToldAsync(Planner));

        // Another text sends nothing again, another day does.
        await ChangeControlAsync(Planner, id, Half(due) with { Title = "Look at the brakes" }, isActive: true);
        await RemindAsync();
        await DeliverAsync();
        Assert.Single(await ToldAsync(Technician));
        await ChangeControlAsync(Planner, id, Half(due.AddDays(-1)), isActive: true);
        await RemindAsync();
        await DeliverAsync();
        Assert.Equal(2, (await ToldAsync(Technician)).Count);
    }

    [Fact]
    public async Task TheDayIsTheOneOfTheSite()
    {
        var lift = await AddIstanbulAssetAsync();
        const int HalfPastTen = (22 * 60) + 30;
        var utcDay = Today.AddDays(1);
        await GoToAsync(At(utcDay, HalfPastTen));
        var late = await AddAsync(Outside(utcDay), lift);
        var here = await AddAsync(Half(utcDay));
        var coming = await AddAsync(Outside(utcDay.AddDays(30)), lift);

        Assert.Equal("Overdue", TextOf(await ReadAsync(late), "state"));
        Assert.Equal("DueSoon", TextOf(await ReadAsync(here), "state"));
        Assert.Equal([late], await IdsAsync("?state=Overdue"));
        Assert.Equal([here], await IdsAsync("?state=DueSoon"));

        var tomorrow = await RecordAsync(Planner, late, utcDay.AddDays(2), "Passed");
        Assert.Equal("control.in_the_future", CodeOf(tomorrow, "performedOn"));
        Assert.Equal(HttpStatusCode.OK, (await RecordAsync(Planner, late, utcDay.AddDays(1), "Passed")).Status);
        Assert.Equal(
            "control.in_the_future", CodeOf(await RecordAsync(Technician, here, utcDay.AddDays(1), "Passed"), "performedOn"));

        // Six in the morning in Istanbul.
        Assert.Equal(At(utcDay.AddDays(23), 3 * 60).UtcDateTime, await Organization.ExecuteAsync(
            "SELECT next_notice_at FROM org.control_plans WHERE id = $1", coming));
    }

    [Fact]
    public async Task AnAssetOutOfUseIsNotRemindedOfButKeepsItsDueDay()
    {
        var due = Today.AddDays(20);
        var id = await AddAsync(Half(due));
        await UseAssetAsync(Pump, isActive: false);
        await GoToAsync(At(due.AddDays(-7)));

        await RemindAsync();
        await RemindAsync();
        await DeliverAsync();

        Assert.Empty(await ToldAsync(Planner));
        Assert.Equal(Text(due), TextOf(await ReadAsync(id), "nextDueOn"));
        Assert.Equal([id], await IdsAsync("?state=DueSoon"));

        await UseAssetAsync(Pump, isActive: true);
        await GoToAsync(At(due.AddDays(-6)));
        await RemindAsync();
        await DeliverAsync();

        Assert.Equal(id, Assert.Single(await ToldAsync(Planner)).GetProperty("controlPlanId").GetGuid());
    }

    /// <summary>The same terms with a company, because nobody of these tests works at the other site.</summary>
    private ControlTerms Outside(DateOnly due) => Half(due) with { InspectorId = null, OutsideBody = "Lift company" };

    /// <summary>Twice a year, by the technician, with a reminder a week before.</summary>
    private ControlTerms Half(DateOnly due) => new(
        "Look at the brake", "LegalInspection", Member, null, "EN 81-20", "Month", 6, Text(due), 7);

    private async Task<Guid> AddAsync(ControlTerms terms, Guid? asset = null)
    {
        var created = await Planner.PostAsync(Controls, new { assetId = asset ?? Pump, terms });
        Assert.True(created.Status == HttpStatusCode.Created, $"control: {created.Status} {created.Body}");
        return created.Id;
    }

    private Task<JsonElement> ReadAsync(Guid id) => Planner.ReadAsync($"{Controls}/{id}");

    private async Task<IEnumerable<Guid>> IdsAsync(string filter) =>
        ItemsOf(await Planner.ReadAsync($"{Controls}{filter}")).Select(row => row.GetProperty("id").GetGuid());

    private async Task<Answer> RecordAsync(
        OrganizationClient person, Guid id, DateOnly day, string outcome, string? note = null)
    {
        var version = (await ReadAsync(id)).GetProperty("version").GetInt32();
        return await person.PostAsync($"{Controls}/{id}/records", new { version, performedOn = Text(day), outcome, note });
    }

    private async Task<Answer> ChangeControlAsync(OrganizationClient person, Guid id, ControlTerms terms, bool isActive)
    {
        var version = (await ReadAsync(id)).GetProperty("version").GetInt32();
        return await person.PutAsync($"{Controls}/{id}", new { version, isActive, terms });
    }

    private async Task RemindAsync()
    {
        await using var worker = CreateWorker();
        using var logs = new LogRecorder();
        logs.Listen(worker);
        await worker.GetRequiredService<ControlSweep>().RunAsync(Token);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("could not be sent", StringComparison.Ordinal));
    }

    private static async Task<IReadOnlyList<JsonElement>> ToldAsync(OrganizationClient person) =>
        [.. ItemsOf(await person.ReadAsync("notifications")).Where(row => TextOf(row, "kind") == "ControlDue")];

    private sealed record ControlTerms(
        string Title, string Type, Guid? InspectorId, string? OutsideBody, string? Standard, string Unit, int Every,
        string NextDueOn, int ReminderDays);
}
