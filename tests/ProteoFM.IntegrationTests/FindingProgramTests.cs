using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The queues of one inspection program.</summary>
public sealed class FindingProgramTests(DatabaseFixture database) : InspectionRoundTestBase(database)
{
    [Fact]
    public async Task AProgramNarrowsTheQueues()
    {
        var procedure = await WeighedAsync();
        var first = await StartedRoundAsync(procedure);
        var second = await StartedRoundAsync(procedure);
        await InspectAsync(first, 0, isDry: false);
        await InspectAsync(second, 0, isDry: false);
        var (one, two) = (ProgramOf(first), ProgramOf(second));

        var ofFirst = Assert.Single(await ListAsync($"findings?state=Open&programId={one}"));
        var ofSecond = Assert.Single(await ListAsync($"findings?state=Open&programId={two}"));

        Assert.NotEqual(IdOf(ofFirst), IdOf(ofSecond));
        Assert.Equal(2, (await ListAsync("findings?state=Open")).Count);
        Assert.Empty(await ListAsync($"findings?state=Open&programId={Guid.CreateVersion7()}"));
    }

    [Fact]
    public async Task AProgramNarrowsTheQueuesOfOpenInspections()
    {
        var procedure = await PublishedWithAsync(new
        {
            type = "yesNo",
            id = Seal,
            phase = "Work",
            label = "Is the seal dry?",
            isRequired = true,
            needsPhotoOnFailure = true,
        });
        var first = await StartedRoundAsync(procedure);
        var second = await StartedRoundAsync(procedure);
        var inspection = await WithoutPhotoAsync(first);
        await WithoutPhotoAsync(second);

        var narrowed = await ListAsync($"inspection-queues/MissingEvidence?programId={ProgramOf(first)}");

        Assert.Equal(inspection, IdOf(Assert.Single(narrowed)));
        Assert.Equal(2, (await ListAsync("inspection-queues/MissingEvidence")).Count);
    }

    private static Guid ProgramOf(JsonElement round) => ItemOf(round).GetProperty("programId").GetGuid();

    private async Task<Guid> WithoutPhotoAsync(JsonElement round)
    {
        var opened = await OpenAsync(Walker, round, 0);
        await AnswerAsync(Walker, opened.Id, Seal, 0, YesNo(Seal, false));
        return opened.Id;
    }

    private async Task<IReadOnlyList<JsonElement>> ListAsync(string path) => ItemsOf(await Planner.ReadAsync(path));
}
