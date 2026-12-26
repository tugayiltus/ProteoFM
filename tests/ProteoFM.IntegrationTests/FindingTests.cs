using System.Net;

using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Each failed item becomes a finding that somebody owns and corrects.</summary>
public sealed class FindingTests(DatabaseFixture database) : FindingTestBase(database)
{
    [Fact]
    public async Task AFailedAnswerBecomesAFinding()
    {
        var work = await StartedWorkAsync(await TwoQuestionsAsync());
        var inspection = (await BeginAsync(Technician.Client, new { workOrderId = work })).Id;

        await HandInAsync(inspection, isDry: false, isQuiet: false);

        var findings = await FindingsOfAsync(inspection);
        Assert.Equal(2, findings.Count);
        var critical = Assert.Single(findings, row => row.GetProperty("isCriticalQuestion").GetBoolean());
        Assert.Equal("Is the seal dry?", TextOf(critical, "title"));
        Assert.Equal("Critical", TextOf(critical, "severity"));
        var other = Assert.Single(findings, row => !row.GetProperty("isCriticalQuestion").GetBoolean());
        Assert.Equal("Medium", TextOf(other, "severity"));
        Assert.All(findings, row =>
        {
            Assert.Equal("Open", TextOf(row, "state"));
            Assert.False(row.GetProperty("isOverdue").GetBoolean());
            Assert.Equal(work, row.GetProperty("work").GetProperty("details").GetProperty("workOrderId").GetGuid());
        });
        Assert.Equal("HandedIn", TextOf((await Admin.ReadAsync($"{Inspections}/{inspection}")).GetProperty("item"), "status"));
    }

    [Fact]
    public async Task WithoutAFailureThereIsNoFinding()
    {
        var inspection = await OwnAsync(await TwoQuestionsAsync());

        await HandInAsync(inspection, isDry: true, isQuiet: true);

        Assert.Empty(await FindingsOfAsync(inspection));
    }

    [Fact]
    public async Task ARepeatedHandInMakesNoSecondFinding()
    {
        var inspection = await OwnAsync(await TwoQuestionsAsync());
        await AnswerAsync(inspection, YesNo(Seal, false), Seal);
        await AnswerAsync(inspection, YesNo(Noise, true), Noise);
        var body = new { version = await InspectionVersionAsync(inspection) };
        var path = $"{Inspections}/{inspection}/submit";
        var key = Guid.NewGuid().ToString();

        var sent = await Task.WhenAll(
            Technician.Client.PostAsync(path, body, key), Technician.Client.PostAsync(path, body, key),
            Technician.Client.PostAsync(path, body));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.OK);
        Assert.Single(await FindingsOfAsync(inspection));
    }

    [Fact]
    public async Task AFindingCanBeWrittenByHand()
    {
        var category = await Admin.PostAsync("asset-categories", new { code = "PUMP", name = "Pumps" });
        var asset = await Admin.PostAsync("assets", new
        {
            facilityId = Organization.FacilityId,
            categoryId = category.Id,
            code = "P-1",
            name = "Pump",
            criticality = "Medium",
        });
        Assert.True(asset.Status == HttpStatusCode.Created, $"asset: {asset.Status} {asset.Body}");
        var work = await CreateWorkAsync(Technician.Member);

        foreach (var (field, id) in new[] { ("workOrderId", work), ("assetId", asset.Id), ("locationId", Organization.FacilityId) })
        {
            var created = await Technician.Client.PostAsync(
                Findings, new Dictionary<string, object> { ["title"] = "It leaks.", ["severity"] = "High", [field] = id });

            Assert.True(created.Status == HttpStatusCode.Created, $"{field}: {created.Status} {created.Body}");
            Assert.Equal("High", TextOf(created.Body.GetProperty("item"), "severity"));
            Assert.Equal(created.Id, (await Technician.Client.ReadAsync($"{Findings}/{created.Id}")).GetProperty("id").GetGuid());
        }
    }

    [Fact]
    public async Task AFindingNeedsExactlyOneTarget()
    {
        var none = await Admin.PostAsync(Findings, new { title = "It leaks.", severity = "High" });
        var two = await Admin.PostAsync(Findings, new
        {
            title = "It leaks.",
            severity = "High",
            locationId = Organization.FacilityId,
            workOrderId = await CreateWorkAsync(),
        });
        var unknown = await Admin.PostAsync(
            Findings, new { title = "It leaks.", severity = "High", locationId = Guid.NewGuid() });

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), none.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), two.Refusal);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "finding.wrong_target"), unknown.Refusal);
    }

    [Fact]
    public async Task TheResponsiblePersonCorrectsIt()
    {
        var (_, id) = await CriticalFindingAsync();
        var mechanic = await SignInAsync("mech", Role.Technician);

        var early = await mechanic.Client.GetAsync($"{Findings}/{id}");
        var assigned = Done(await TryAssignFindingAsync(Admin, id, mechanic.Member));
        var mine = ItemsOf(await mechanic.Client.ReadAsync($"{Findings}?mine=true"));
        var corrected = await CorrectAsync(mechanic.Client, id);
        var again = await TryCorrectAsync(mechanic.Client, id);

        Assert.Equal(NotFound, early.Refusal);
        Assert.Equal("InCorrection", StateOf(assigned));
        Assert.Equal(id, Assert.Single(mine).GetProperty("id").GetGuid());
        Assert.Equal("AwaitingVerification", StateOf(corrected));
        var correction = Assert.Single(corrected.Body.GetProperty("corrections").EnumerateArray());
        Assert.Equal("The seal was old.", TextOf(correction, "rootCause"));
        Assert.Equal("Change it every year.", TextOf(correction, "prevention"));
        Assert.Equal(WrongState, again.Refusal);
        var history = ItemsOf(await Admin.ReadAsync($"{Findings}/{id}/history"));
        Assert.Equal(
            ["finding.corrected", "finding.assigned", "finding.created"], history.Select(row => TextOf(row, "action")));
        Assert.NotNull(TextOf(history[1], "toName"));
    }

    [Fact]
    public async Task OnlyAPlannerNamesTheResponsiblePerson()
    {
        var (_, id) = await CriticalFindingAsync();
        var requester = await SignInAsync("ask", Role.Requester);

        var byTechnician = await TryAssignFindingAsync(Technician.Client, id, Technician.Member);
        var toRequester = await TryAssignFindingAsync(Admin, id, requester.Member);
        var past = await TryAssignFindingAsync(Admin, id, Technician.Member, Api.Clock.GetUtcNow().AddMinutes(-1));
        var stranger = await TryCorrectAsync(Technician.Client, id);

        Assert.Equal(Forbidden, byTechnician.Refusal);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "finding.wrong_target"), toRequester.Refusal);
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), past.Refusal);
        Assert.Equal(Forbidden, stranger.Refusal);
        Assert.Equal("Open", StateOf(await ReadFindingAsync(id)));
    }

    [Fact]
    public async Task ALateFindingKeepsItsDateWhenThePersonOrTheSeverityChanges()
    {
        var id = await WrittenAsync();
        await AssignFindingAsync(id, Technician.Member);
        await PassAsync(TimeSpan.FromDays(4));
        var late = (await ReadFindingAsync(id)).GetProperty("item");
        var dueAt = late.GetProperty("dueAt").GetDateTimeOffset();

        var person = Done(await TryAssignFindingAsync(Planner.Client, id, Planner.Member, dueAt, "Medium"));
        var severity = Done(await TryAssignFindingAsync(Planner.Client, id, Planner.Member, dueAt, "High"));
        var past = await TryAssignFindingAsync(Planner.Client, id, Planner.Member, dueAt.AddHours(1), "High");

        Assert.True(late.GetProperty("isOverdue").GetBoolean());
        Assert.Equal(Planner.Member, person.Body.GetProperty("item").GetProperty("responsibleId").GetGuid());
        var item = severity.Body.GetProperty("item");
        Assert.Equal("High", TextOf(item, "severity"));
        Assert.Equal(dueAt, item.GetProperty("dueAt").GetDateTimeOffset());
        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), past.Refusal);
    }

    [Fact]
    public async Task TheFindingSaysWhetherThePersonMaySeeItsInspection()
    {
        var (_, id) = await CriticalFindingAsync();
        var mechanic = await SignInAsync("mech", Role.Technician);
        await AssignFindingAsync(id, mechanic.Member);
        var written = await WrittenAsync();

        Assert.False(await CanSeeInspectionAsync(mechanic.Client, id));
        Assert.True(await CanSeeInspectionAsync(Technician.Client, id));
        Assert.True(await CanSeeInspectionAsync(Admin, id));
        Assert.False(await CanSeeInspectionAsync(Admin, written));
    }

    [Fact]
    public async Task ACriticalQuestionStaysCritical()
    {
        var (_, id) = await CriticalFindingAsync();
        var written = await WrittenAsync();

        var lowered = await TryAssignFindingAsync(Admin, id, Technician.Member, severity: "Low");
        var changed = await TryAssignFindingAsync(Admin, written, Technician.Member, severity: "Low");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "finding.critical_question"), lowered.Refusal);
        Assert.Equal("Low", TextOf(Done(changed).Body.GetProperty("item"), "severity"));
    }

    [Fact]
    public async Task TheSlowerPersonHearsOfIt()
    {
        var id = await WrittenAsync();
        var body = new { version = 1, severity = "High", responsibleId = Technician.Member, dueAt = InThreeDays };

        var sent = await Task.WhenAll(
            Admin.PostAsync($"{Findings}/{id}/assign", body), Planner.Client.PostAsync($"{Findings}/{id}/assign", body));

        Assert.Single(sent, answer => answer.Status == HttpStatusCode.OK);
        Assert.Equal(Outdated, Assert.Single(sent, answer => answer.Status != HttpStatusCode.OK).Refusal);
    }

    private static async Task<bool> CanSeeInspectionAsync(OrganizationClient person, Guid id) =>
        (await person.ReadAsync($"{Findings}/{id}")).GetProperty("canSeeInspection").GetBoolean();
}
