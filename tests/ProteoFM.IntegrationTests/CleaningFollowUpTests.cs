using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>What is wrong at a place becomes one work, however often it is reported.</summary>
public sealed class CleaningFollowUpTests(DatabaseFixture database, StorageFixture storage)
    : CleaningTestBase(database, storage), IClassFixture<StorageFixture>
{
    private static Guid? WorkOf(JsonElement round, int index = 0)
    {
        var id = StopsOf(round)[index].GetProperty("followUpWorkOrderId");
        return id.ValueKind == JsonValueKind.Null ? null : id.GetGuid();
    }

    private Task<object?> CountAsync(string table) =>
        Organization.ExecuteAsync($"SELECT count(*) FROM org.{table} WHERE tenant_id = $1", Organization.Id);

    /// <summary>Another way for work to end than through the steps of a person, which other tests cover.</summary>
    private Task<object?> EndAsync(Guid work) => Organization.ExecuteAsync(
        "UPDATE org.work_orders SET status = 'Closed', closed_at = created_at WHERE id = $1", work);

    [Fact]
    public async Task ANonconformityThatIsReportedAgainMakesOneFollowUp()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var first = await StartCleaningAsync(program);
        await CleanAsync(first, 0, isClean: false);
        var work = WorkOf(await CleaningAsync(first));
        Assert.NotNull(work);

        Api.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = await StartCleaningAsync(program);
        await CleanAsync(second, 0, isClean: false);

        Assert.Equal(work, WorkOf(await CleaningAsync(second)));
        Assert.Equal(1L, await CountAsync("work_orders"));
        Assert.Equal(2L, await CountAsync("findings"));
        Assert.Equal(2, await Organization.ExecuteAsync(
            "SELECT reports FROM org.cleaning_follow_ups WHERE tenant_id = $1", Organization.Id));
    }

    [Fact]
    public async Task TwoReportsAtTheSameMomentMakeOneFollowUp()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var first = await StartCleaningAsync(program);
        var second = await StartCleaningAsync(program);
        var inspections = new[] { await PrepareAsync(first, 0, isClean: false), await PrepareAsync(second, 0, isClean: false) };

        await Task.WhenAll(inspections.Select(SubmitAsync));

        Assert.Equal(1L, await CountAsync("work_orders"));
        Assert.Equal(1L, await CountAsync("cleaning_follow_ups"));
        var work = WorkOf(await CleaningAsync(first));
        Assert.NotNull(work);
        Assert.Equal(work, WorkOf(await CleaningAsync(second)));
    }

    [Fact]
    public async Task TwoFailedQuestionsOfOneVisitMakeOneFollowUp()
    {
        var procedure = await PublishedWithAsync(
            new { type = "yesNo", id = Seal, phase = "Work", label = "Is it clean?", isRequired = true },
            new { type = "yesNo", id = Noise, phase = "Work", label = "Is there soap?", isRequired = true, isCritical = true },
            PhotoField(Before, "Start"), PhotoField(After, "HandOver"));
        var program = await TryAddCleaningAsync(Daily(Stop(procedure, Places[0])), Terms());
        var round = await StartCleaningAsync(program.Id);
        var inspection = await PrepareAsync(round, 0, isClean: false);
        await AnswerAsync(Walker, inspection, Noise, 0, YesNo(Noise, false));
        await SubmitAsync(inspection);

        Assert.Equal(2L, await CountAsync("findings"));
        var work = WorkOf(await CleaningAsync(round));
        Assert.Equal(1L, await CountAsync("work_orders"));

        // The gravest question gives the work its name.
        Assert.Contains("Is there soap?", TextOf(await Planner.ReadAsync($"work-orders/{work}"), "title"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterTheWorkEndedANewReportMakesNewWork()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        var first = await StartCleaningAsync(program);
        await CleanAsync(first, 0, isClean: false);
        var work = WorkOf(await CleaningAsync(first))!.Value;
        await EndAsync(work);
        Api.Clock.Advance(TimeSpan.FromMinutes(5));

        var second = await StartCleaningAsync(program);
        await CleanAsync(second, 0, isClean: false);

        var next = WorkOf(await CleaningAsync(second));
        Assert.NotNull(next);
        Assert.NotEqual(work, next);

        // The first round still names the work of its own time.
        Assert.Equal(work, WorkOf(await CleaningAsync(first)));
        Assert.Equal(2L, await CountAsync("cleaning_follow_ups"));
    }

    [Fact]
    public async Task EachPlaceHasItsOwnFollowUpAndACleanPlaceHasNone()
    {
        var round = await StartedCleaningAsync();
        await CleanAsync(round, 0, isClean: false);
        await CleanAsync(round, 1, isClean: false);
        await CleanAsync(round, 2);

        var after = await CleaningAsync(round);
        Assert.NotNull(WorkOf(after, 0));
        Assert.NotNull(WorkOf(after, 1));
        Assert.NotEqual(WorkOf(after, 0), WorkOf(after, 1));
        Assert.Null(WorkOf(after, 2));
    }

    /// <summary>The finding of the second report has no work of its own, and a planner cannot give it one beside the first.</summary>
    [Fact]
    public async Task APlannerCannotAddASecondWork()
    {
        var program = (await AddCleaningAsync(places: Places[0])).Id;
        await CleanAsync(await StartCleaningAsync(program), 0, isClean: false);
        var second = await CleanAsync(await StartCleaningAsync(program), 0, isClean: false);
        var finding = IdOf(Assert.Single(ItemsOf(await Planner.ReadAsync($"findings?inspectionId={second}"))));

        var refused = await Planner.PostAsync($"findings/{finding}/create-order", new { });

        Assert.Equal((HttpStatusCode.Conflict, "cleaning.work_exists"), refused.Refusal);
        Assert.Equal(1L, await CountAsync("work_orders"));
    }
}
