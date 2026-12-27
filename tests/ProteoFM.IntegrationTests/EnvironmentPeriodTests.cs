using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>Each period of an obligation stands in the list and in the totals, also when nobody measured anything.</summary>
public sealed class EnvironmentPeriodTests(DatabaseFixture database) : EnvironmentTestBase(database)
{
    private static readonly (HttpStatusCode, string) Recorded =
        (HttpStatusCode.Conflict, "environment.already_recorded");

    [Fact]
    public async Task AMissingMeasurementIsNeverWithinTheLimit()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 100);
        await RecordAsync(id, 40);

        // The second period is over, the third one still has its days of grace.
        await PassAsync(TimeSpan.FromDays((3 * Week) + 1));

        Assert.Equal(["Within", "Missing", "Waiting", "Waiting"], await StatesAsync(id));
        var missing = (await PeriodsAsync(id))[1];
        Assert.Equal(JsonValueKind.Null, missing.GetProperty("value").ValueKind);
        Assert.True(missing.GetProperty("isLate").GetBoolean());
        var counts = CountsOf(await ReadObligationAsync(id));
        Assert.Equal(
            (4, 1, 1, 2, 0),
            (Count(counts, "total"), Count(counts, "within"), Count(counts, "missing"), Count(counts, "waiting"),
                Count(counts, "outside")));
        Assert.Equal([id], await FoundAsync("hasMissing=true"));
        Assert.Empty(await FoundAsync("hasMissing=false"));
    }

    [Fact]
    public async Task APeriodIsInTimeUntilItsGraceIsOver()
    {
        var id = await ObligationAsync();

        await PassAsync(TimeSpan.FromDays(Week + Grace - 1));
        Assert.Equal("Waiting", (await StatesAsync(id))[0]);

        await PassAsync(TimeSpan.FromDays(1));
        Assert.Equal("Missing", (await StatesAsync(id))[0]);
    }

    [Fact]
    public async Task ALateRecordCountsAndStaysLate()
    {
        var id = await ObligationAsync();
        await LimitAsync(id, least: null, most: 100);
        await PassAsync(TimeSpan.FromDays(Week + Grace));

        await RecordAsync(id, 40);

        var first = (await PeriodsAsync(id))[0];
        Assert.Equal("Within", TextOf(first, "state"));
        Assert.True(first.GetProperty("isLate").GetBoolean());
        Assert.Equal("Late", TextOf(Assert.Single(await BreachesAsync(id)), "kind"));
    }

    [Fact]
    public async Task APeriodHasOneRecordAndOneOpenForm()
    {
        var id = await ObligationAsync();
        var key = Guid.NewGuid().ToString();

        Assert.Equal(HttpStatusCode.Created, (await OpenPeriodAsync(id, key: key)).Status);
        Assert.Equal(Replayed, (await OpenPeriodAsync(id, key: key)).Refusal);
        Assert.Equal(
            (HttpStatusCode.Conflict, "inspection.already_open"), (await OpenPeriodAsync(id)).Refusal);
        var form = (await PeriodsAsync(id))[0].GetProperty("inspectionId").GetGuid();
        await AnswerAsync(form, new { type = "number", fieldId = Amount, value = 40 }, Amount);
        Done(await StepAsync(Technician.Client, form, "submit"));

        Assert.Equal(Recorded, (await OpenPeriodAsync(id)).Refusal);
        Assert.Equal(1L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.environment_periods WHERE obligation_id = $1", id));
    }

    [Fact]
    public async Task AFormWithoutTheNumberRecordsNothing()
    {
        // The form itself would do without it.
        await PublishFieldsAsync(Form, AmountField(isRequired: false));
        var id = await ObligationAsync();
        var form = (await OpenPeriodAsync(id)).Id;

        var refused = await StepAsync(Technician.Client, form, "submit");

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "inspection.incomplete"), refused.Refusal);
        Assert.Equal("Waiting", (await StatesAsync(id))[0]);
    }

    [Fact]
    public async Task ACancelledFormLeavesThePeriodOpen()
    {
        var id = await ObligationAsync();
        var form = (await OpenPeriodAsync(id)).Id;

        Done(await CancelAsync(Admin, form));

        Assert.Equal("Waiting", (await StatesAsync(id))[0]);
        await RecordAsync(id, 40);
        Assert.Equal("Unjudged", (await StatesAsync(id))[0]);
    }

    [Fact]
    public async Task OnlyAPeriodThatHasBegunCanBeRecorded()
    {
        var id = await ObligationAsync();

        Assert.Equal(NotFound, (await OpenPeriodAsync(id, step: 1)).Refusal);
        Assert.Equal(NotFound, (await Technician.Client.PostAsync(
            $"{Obligations}/{id}/periods/{Text(First.AddDays(1))}/record", new { })).Refusal);
    }

    [Fact]
    public async Task AFormThatMeasuresInAnotherUnitDoesNotFitAnyMore()
    {
        var id = await ObligationAsync();
        await PublishFieldsAsync(Form, AmountField("l"));

        Assert.Equal(
            (HttpStatusCode.Conflict, "environment.form_changed"), (await OpenPeriodAsync(id)).Refusal);
    }

    [Fact]
    public async Task OnlyWhoSeesToItRecordsAndOthersDoNotSeeIt()
    {
        var other = await SignInAsync("other", Role.Technician);
        var id = await ObligationAsync();

        Assert.Equal(Forbidden, (await OpenPeriodAsync(id, person: Planner.Client)).Refusal);
        Assert.Equal(NotFound, (await OpenPeriodAsync(id, person: other.Client)).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"{Obligations}/{id}")).Refusal);
        Assert.Equal(NotFound, (await other.Client.GetAsync($"{Obligations}/{id}/periods")).Refusal);
        var list = await other.Client.ReadAsync(Obligations);
        Assert.Empty(ItemsOf(list));
        Assert.Equal(0, list.GetProperty("total").GetInt32());

        var team = await CreateTeamAsync(other.Member);
        var changed = await Planner.Client.PutAsync($"{Obligations}/{id}", new
        {
            version = 1,
            name = "Waste water",
            source = "The house rules, page 3",
            responsibleId = (Guid?)null,
            teamId = team,
            endsOn = (string?)null,
        });
        Assert.Equal(HttpStatusCode.OK, changed.Status);
        Assert.Equal(HttpStatusCode.Created, (await OpenPeriodAsync(id, person: other.Client)).Status);
        Assert.Equal(NotFound, (await Technician.Client.GetAsync($"{Obligations}/{id}")).Refusal);
    }

    [Fact]
    public async Task ATechnicianDoesNotSetAnObligationUp()
    {
        Assert.Equal(Forbidden, (await Technician.Client.PostAsync(Obligations, Weekly())).Refusal);
    }

    [Theory]
    [InlineData("procedureId")]
    [InlineData("fieldId")]
    [InlineData("responsibleId")]
    public async Task AnUnknownRelationIsRefused(string field)
    {
        var refused = await Planner.Client.PostAsync(Obligations, Weekly((field, Guid.NewGuid())));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.Equal([field], refused.Fields);
    }

    [Fact]
    public async Task ThePastCannotBeAskedForOrTakenAway()
    {
        var late = await Planner.Client.PostAsync(Obligations, Weekly(("startsOn", Text(Today.AddDays(-Week)))));
        Assert.Equal(["startsOn"], late.Fields);
        var id = await ObligationAsync();

        var refused = await Planner.Client.PutAsync($"{Obligations}/{id}", new
        {
            version = 1,
            name = "Waste water",
            source = "The house rules, page 3",
            responsibleId = Technician.Member,
            endsOn = Text(Today.AddDays(-1)),
        });

        Assert.Equal(["endsOn"], refused.Fields);
    }

    [Fact]
    public async Task TheFirstAndTheLastDayOfAllBreakNothing()
    {
        foreach (var day in new[] { DateOnly.MinValue, DateOnly.MaxValue })
        {
            var refused = await Planner.Client.PostAsync(Obligations, Weekly(("startsOn", Text(day))));
            Assert.Equal(["startsOn"], refused.Fields);
        }

        // The end is only compared, so it can be any later day.
        var id = await ObligationAsync(("endsOn", Text(DateOnly.MaxValue)));
        Assert.Equal(["Waiting"], await StatesAsync(id));
    }

    private async Task<IReadOnlyList<Guid>> FoundAsync(string query) =>
        [.. ItemsOf(await Admin.ReadAsync($"{Obligations}?{query}")).Select(row => row.GetProperty("id").GetGuid())];
}
