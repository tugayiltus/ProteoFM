using Microsoft.Extensions.DependencyInjection;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Integrations;

namespace ProteoFM.IntegrationTests;

/// <summary>A02 (ADR-0081): lines without an answer go out again by themselves, a few times.</summary>
[Collection(nameof(RunsAlone))]
public sealed class LedgerSweepTests(DatabaseFixture database) : LedgerTestBase(database)
{
    private const int MostAttempts = 6;
    private const int GrowingWait = 4;

    [Fact]
    public async Task ALineWithoutAnAnswerGoesAgainUntilAPersonHasToLook()
    {
        var connector = await ConnectAsync();
        var work = await StartWorkAsync(Machine);
        await AddServiceAsync(work, 900);
        Ledger.LosesAnswers = true;
        await SendAsync(connector, work);
        await DeliverAsync();
        await SweepAsync();
        await DeliverAsync();
        Assert.Single(Ledger.Requests);

        for (var attempt = 1; attempt < MostAttempts; attempt++)
        {
            Api.Clock.Advance(TimeSpan.FromMinutes(Math.Pow(GrowingWait, attempt - 1) * 1.2));
            await SweepAsync();
            await DeliverAsync();
        }

        Assert.Equal(MostAttempts, Ledger.Requests.Count);
        Assert.Single(Ledger.Booked);
        Assert.Equal(0L, await Organization.ExecuteAsync(
            "SELECT count(*) FROM org.ledger_lines WHERE tenant_id = $1 AND next_try_at IS NOT NULL", Organization.Id));
    }

    private async Task SweepAsync()
    {
        await using var worker = CreateLedgerWorker();
        await worker.GetRequiredService<IntegrationSweep>().RunAsync(Token);
    }
}
