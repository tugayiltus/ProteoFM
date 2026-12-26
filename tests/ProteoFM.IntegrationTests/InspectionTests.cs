using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Beginning, starting and cancelling an inspection, and what it does to its work.</summary>
public sealed class InspectionTests(DatabaseFixture database) : InspectionTestBase(database)
{
    [Fact]
    public async Task ANewerVersionChangesNothing()
    {
        var procedure = await PublishedAsync("Is the seal dry?");
        var ofWork = await OfWorkAsync(procedure);
        var alone = await OwnAsync(procedure);

        await PublishAsync(procedure, "Is the seal new?");

        foreach (var id in new[] { ofWork, alone })
        {
            var asked = await Technician.Client.ReadAsync($"{Inspections}/{id}/procedure");
            Assert.Equal(1, asked.GetProperty("number").GetInt32());
            Assert.Equal("Is the seal dry?", TextOf(
                asked.GetProperty("definition").GetProperty("sections")[0].GetProperty("fields")[0], "label"));
        }
    }

    [Fact]
    public async Task WorkHasOneOpenInspection()
    {
        var work = await StartedWorkAsync(await PublishedAsync());
        var first = await BeginAsync(Technician.Client, new { workOrderId = work });

        Assert.Equal(
            (HttpStatusCode.Conflict, "inspection.already_open"),
            (await Technician.Client.PostAsync(Inspections, new { workOrderId = work })).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(Admin, first.Id)).Status);
        await BeginAsync(Technician.Client, new { workOrderId = work });
    }

    [Fact]
    public async Task TwoRequestsAtOnceBeginOne()
    {
        var work = await StartedWorkAsync(await PublishedAsync());

        var answers = await Task.WhenAll(
            Technician.Client.PostAsync(Inspections, new { workOrderId = work }),
            Technician.Client.PostAsync(Inspections, new { workOrderId = work }));

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.Conflict], answers.Select(answer => answer.Status).Order());
    }

    [Fact]
    public async Task ItShowsWhatItsWorkHas()
    {
        var begun = (await BeginAsync(Technician.Client, new
        {
            workOrderId = await StartedWorkAsync(await PublishedAsync()),
        })).Body;

        var item = begun.GetProperty("item");
        Assert.Equal("Open", TextOf(item, "status"));
        Assert.Equal("Pump leaks", TextOf(item.GetProperty("work"), "title"));
        Assert.Equal("Check the pump", TextOf(item.GetProperty("procedure"), "title"));
        Assert.NotNull(TextOf(item, "assigneeName"));
        Assert.Equal(JsonValueKind.String, item.GetProperty("startedAt").ValueKind);
        Assert.True(begun.GetProperty("canAnswer").GetBoolean());
        Assert.False(begun.GetProperty("canCancel").GetBoolean());
    }

    [Fact]
    public async Task OnlyWorkInProgressWithAProcedureTakesOne()
    {
        var plain = await CreateWorkAsync(Technician.Member);
        await ActAsync(Technician.Client, plain, "start");
        Assert.Equal(
            (HttpStatusCode.UnprocessableEntity, "inspection.no_procedure"),
            (await Technician.Client.PostAsync(Inspections, new { workOrderId = plain })).Refusal);

        var waiting = await SaveWorkAsync(
            ("procedure", new { procedureId = await PublishedAsync(), number = 1 }),
            ("assignment", new { assigneeId = Technician.Member }));
        Assert.Equal(
            NotOpen, (await Technician.Client.PostAsync(Inspections, new { workOrderId = waiting })).Refusal);
        Assert.Equal(Forbidden, (await Admin.PostAsync(Inspections, new { workOrderId = waiting })).Refusal);
    }

    [Fact]
    public async Task APlannerPlansOneForATechnician()
    {
        var dueAt = DateTimeOffset.UtcNow.AddDays(1);
        var planned = await BeginAsync(Admin, Alone(await PublishedAsync(), Technician.Member, dueAt: dueAt));
        Assert.Equal(JsonValueKind.Null, planned.Body.GetProperty("item").GetProperty("startedAt").ValueKind);

        Assert.Equal(Forbidden, (await StepAsync(Admin, planned.Id, "start")).Refusal);
        var started = await StepAsync(Technician.Client, planned.Id, "start");

        Assert.Equal(HttpStatusCode.OK, started.Status);
        Assert.True(started.Body.GetProperty("canAnswer").GetBoolean());
        Assert.Equal(NotOpen, (await StepAsync(Technician.Client, planned.Id, "start")).Refusal);
    }

    [Fact]
    public async Task ATechnicianBeginsOneOnlyForThemselves()
    {
        var other = await SignInAsync("other", Role.Technician);
        var procedure = await PublishedAsync();

        Assert.Equal(
            Forbidden,
            (await Technician.Client.PostAsync(Inspections, Alone(procedure, other.Member))).Refusal);
        await OwnAsync(procedure);
    }

    /// <summary>A technician chooses among the published procedures and does not have to know their own membership.</summary>
    [Fact]
    public async Task ATechnicianFindsAProcedureAndBeginsWithIt()
    {
        var procedure = await PublishedAsync();
        await PublishAsync(procedure, "Is the seal new?");
        await ArchiveAsync(await PublishedAsync());

        var offered = (await Technician.Client.ReadAsync($"{Inspections}/procedures?search=pump")).GetProperty("items");

        var choice = Assert.Single(offered.EnumerateArray());
        Assert.Equal(["code", "id", "number", "title"], choice.EnumerateObject().Select(value => value.Name).Order());
        Assert.Equal(procedure, choice.GetProperty("id").GetGuid());
        Assert.Equal(2, choice.GetProperty("number").GetInt32());
        Assert.Equal(Forbidden, (await Technician.Client.GetAsync("procedures")).Refusal);

        var begun = await BeginAsync(Technician.Client, new
        {
            facilityId = Organization.FacilityId,
            procedure = new { procedureId = procedure, number = 2 },
        });
        Assert.Equal(JsonValueKind.String, begun.Body.GetProperty("item").GetProperty("startedAt").ValueKind);
        Assert.True(begun.Body.GetProperty("canAnswer").GetBoolean());
    }

    [Fact]
    public async Task OnlyATechnicianCanLeaveThePersonOut()
    {
        var procedure = await PublishedAsync();
        var requester = await SignInAsync("req", Role.Requester);
        var body = new
        {
            facilityId = Organization.FacilityId,
            procedure = new { procedureId = procedure, number = 1 },
        };

        var planner = await Admin.PostAsync(Inspections, body);

        Assert.Equal(HttpStatusCode.BadRequest, planner.Status);
        Assert.Equal(["assigneeId"], planner.Fields);
        Assert.Equal(Forbidden, (await requester.Client.PostAsync(Inspections, body)).Refusal);
        Assert.Equal(Forbidden, (await requester.Client.GetAsync($"{Inspections}/procedures")).Refusal);
        Assert.Single((await Admin.ReadAsync($"{Inspections}/procedures")).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task APlaceOfAnotherFacilityIsRefused()
    {
        var other = await Admin.AddFacilityAsync("OTHER");

        var answer = await Admin.PostAsync(
            Inspections, Alone(await PublishedAsync(), Technician.Member, location: other));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.Status);
    }

    [Fact]
    public async Task WorkAndPlaceTogetherAreRefused()
    {
        var answer = await Technician.Client.PostAsync(
            Inspections, new { workOrderId = Guid.NewGuid(), assigneeId = Technician.Member });

        Assert.Equal(HttpStatusCode.BadRequest, answer.Status);
        Assert.Equal(["assigneeId"], answer.Fields);
    }

    [Fact]
    public async Task ARepeatedRequestBeginsNoSecondOne()
    {
        var body = Alone(await PublishedAsync(), Technician.Member);
        var key = Guid.NewGuid().ToString();

        var first = await Technician.Client.PostAsync(Inspections, body, key);
        var second = await Technician.Client.PostAsync(Inspections, body, key);

        Assert.Equal(HttpStatusCode.Created, first.Status);
        Assert.Equal((HttpStatusCode.Conflict, "idempotency.replayed"), second.Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.inspections WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task OnlyAPlannerCancels()
    {
        var own = await OwnAsync(await PublishedAsync());

        Assert.Equal(Forbidden, (await CancelAsync(Technician.Client, own)).Refusal);
        Assert.Equal(HttpStatusCode.OK, (await CancelAsync(Admin, own)).Status);
        Assert.Equal(NotOpen, (await CancelAsync(Admin, own)).Refusal);
    }

    [Fact]
    public async Task CancelledWorkTakesItsInspectionAlong()
    {
        var work = await StartedWorkAsync(await PublishedAsync());
        var inspection = await BeginAsync(Technician.Client, new { workOrderId = work });

        await ActAsync(Admin, work, "cancel", version => new { version, reason = "Not needed." });

        var read = await Admin.ReadAsync($"{Inspections}/{inspection.Id}");
        Assert.Equal("Cancelled", TextOf(read.GetProperty("item"), "status"));
        Assert.Equal("Not needed.", TextOf(read, "cancelReason"));
    }

    [Fact]
    public async Task WorkWaitsOnlyForAFormThatWasBegun()
    {
        var procedure = await PublishedAsync();
        var untouched = await StartedWorkAsync(procedure);
        await SubmitWorkAsync(untouched, HttpStatusCode.OK);

        var work = await StartedWorkAsync(procedure);
        var inspection = await BeginAsync(Technician.Client, new { workOrderId = work });
        var refused = await SubmitWorkAsync(work, HttpStatusCode.UnprocessableEntity);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "work_order.inspection_open"), refused.Refusal);
        await CancelAsync(Admin, inspection.Id);
        await SubmitWorkAsync(work, HttpStatusCode.OK);
    }

    private async Task<Answer> SubmitWorkAsync(Guid work, HttpStatusCode expected)
    {
        var version = (int)(await Organization.ExecuteAsync("SELECT version FROM org.work_orders WHERE id = $1", work))!;
        var answer = await Technician.Client.PostAsync(
            $"work-orders/{work}/submit", new { version, solution = "The seal is new." });
        Assert.True(answer.Status == expected, $"submit: {answer.Status} {answer.Body}");
        return answer;
    }
}
