using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Integrations;

namespace ProteoFM.IntegrationTests;

/// <summary>A02 (ADR-0081): the cost of work goes into an outside ledger line by line, each line once.</summary>
[Collection(nameof(RunsAlone))]
public sealed class LedgerLineTests(DatabaseFixture database) : LedgerTestBase(database)
{
    [Fact]
    public async Task EveryLineOfTheWorkGetsItsOwnNumber()
    {
        var connector = await ConnectAsync();
        var work = await AddFourLinesAsync();
        await AddCostAsync(20, new { workOrderId = work });

        var sent = await SucceedAsync(TrySendAsync(connector, work));
        Assert.Equal((4, 1), (sent.Body.GetProperty("added").GetInt32(), sent.Body.GetProperty("otherCosts").GetInt32()));
        Assert.All(ItemsOf(sent.Body), line => Assert.Equal("Waiting", TextOf(line, "state")));
        await DeliverAsync();

        var number = await NumberOfAsync(work);
        Assert.Equal(
            [
                (LedgerLineKind.Issue, 3m, LedgerUnit.Piece, 1500m),
                (LedgerLineKind.Return, -1m, LedgerUnit.Piece, -500m),
                (LedgerLineKind.Labour, 120m, LedgerUnit.Minute, 200m),
                (LedgerLineKind.OutsideService, 1m, LedgerUnit.Service, 900m),
            ],
            Ledger.Booked.OrderBy(row => row.Kind).Select(row => (row.Kind, row.Quantity, row.Unit, row.Amount)));
        Assert.All(Ledger.Booked, row => Assert.Equal(
            (number, Lira, "OPS", "books"), (row.WorkOrderNumber, row.Currency, row.CostCentre, row.SourceSystem)));
        var lines = await LinesOfAsync(work);
        Assert.All(lines, line => Assert.Equal("Accepted", TextOf(line, "state")));
        Assert.Equal(4, lines.Select(line => TextOf(line, "acceptanceNumber")).Distinct().Count());
    }

    /// <summary>A02-T: one of four lines is refused, and only that one goes out again.</summary>
    [Fact]
    public async Task OnlyTheRefusedLineGoesAgain()
    {
        var connector = await ConnectAsync();
        var work = await AddFourLinesAsync();
        Ledger.Refuse = posting => posting.Kind == LedgerLineKind.Labour ? LedgerProblem.CostCentreUnknown : null;
        await SendAsync(connector, work);
        await DeliverAsync();
        var refused = await LineOfAsync(work, "Labour");
        Assert.Equal(("Refused", "CostCentreUnknown"), (TextOf(refused, "state"), TextOf(refused, "problem")));
        Assert.Equal(3, (await LinesOfAsync(work)).Count(line => TextOf(line, "state") == "Accepted"));
        var accepted = await LineOfAsync(work, "Issue");
        Ledger.Refuse = _ => null;
        Ledger.Requests.Clear();

        Assert.Equal(0, await SendAsync(connector, work));
        Assert.Equal(Refused("ledger.not_failed"), (await RepeatAsync(Admin, accepted)).Refusal);
        await SucceedAsync(RepeatAsync(Admin, refused));
        Assert.Equal(Outdated, (await RepeatAsync(Admin, refused)).Refusal);
        await DeliverAsync();

        Assert.Equal(refused.GetProperty("id").GetGuid(), Assert.Single(Ledger.Requests).LineId);
        Assert.Equal(4, Ledger.Booked.Count);
        Assert.Equal("Accepted", TextOf(await LineOfAsync(work, "Labour"), "state"));
    }

    /// <summary>A02-T: the correction of a line in a closed period is no second expense.</summary>
    [Fact]
    public async Task ACorrectionInAClosedPeriodNamesTheFirstLine()
    {
        var connector = await ConnectAsync();
        var work = await StartWorkAsync(Machine);
        var cost = await AddServiceAsync(work, 900);
        await SendAsync(connector, work);
        await DeliverAsync();
        var first = await LineOfAsync(work, "OutsideService");
        Ledger.Refuse = posting => posting.Kind == LedgerLineKind.Correction ? null : LedgerProblem.PeriodClosed;

        await TakeBackAsync(cost);
        Assert.Equal(1, await SendAsync(connector, work));
        await DeliverAsync();

        var expense = Assert.Single(Ledger.Booked, row => row.Kind != LedgerLineKind.Correction);
        var correction = Assert.Single(Ledger.Booked, row => row.Kind == LedgerLineKind.Correction);
        Assert.Equal(TextOf(first, "acceptanceNumber"), correction.CorrectsNumber);
        Assert.Equal(
            (-900m, -1m, expense.BookedOn, "OPS"),
            (correction.Amount, correction.Quantity, correction.BookedOn, correction.CostCentre));
        var line = await LineOfAsync(work, "Correction");
        Assert.Equal(first.GetProperty("id").GetGuid(), line.GetProperty("correctsId").GetGuid());
        Assert.Equal(TextOf(first, "acceptanceNumber"), TextOf(line, "correctsNumber"));
    }

    [Fact]
    public async Task ACorrectionWaitsUntilTheLedgerHasTheFirstLine()
    {
        var connector = await ConnectAsync();
        var work = await StartWorkAsync(Machine);
        var cost = await AddServiceAsync(work, 900);
        Ledger.Refuse = _ => LedgerProblem.Rejected;
        await SendAsync(connector, work);
        await DeliverAsync();

        await TakeBackAsync(cost);
        await SendAsync(connector, work);
        await DeliverAsync();
        Assert.Equal("Waiting", TextOf(await LineOfAsync(work, "Correction"), "state"));
        Assert.Single(Ledger.Requests);

        Ledger.Refuse = _ => null;
        await SucceedAsync(RepeatAsync(Admin, await LineOfAsync(work, "OutsideService")));
        await DeliverAsync();

        Assert.Equal([LedgerLineKind.OutsideService, LedgerLineKind.Correction], Ledger.Booked.Select(row => row.Kind));
        Assert.Equal("Accepted", TextOf(await LineOfAsync(work, "Correction"), "state"));
    }

    [Fact]
    public async Task ACostThatWasTakenBackBeforeItWasSentStaysHere()
    {
        var connector = await ConnectAsync();
        var work = await StartWorkAsync(Machine);
        await TakeBackAsync(await AddServiceAsync(work, 900));

        Assert.Equal(0, await SendAsync(connector, work));
        Assert.Empty(await LinesOfAsync(work));
    }

    /// <summary>The ledger has the line, but its answer got lost. The next attempt has the same key.</summary>
    [Fact]
    public async Task ALostAnswerBooksNothingTwice()
    {
        var connector = await ConnectAsync();
        var work = await StartWorkAsync(Machine);
        await AddServiceAsync(work, 900);
        Ledger.LosesAnswers = true;
        await SendAsync(connector, work);
        await DeliverAsync();
        var lost = await LineOfAsync(work, "OutsideService");
        Assert.Equal(("Failed", "NoAnswer"), (TextOf(lost, "state"), TextOf(lost, "problem")));

        Ledger.LosesAnswers = false;
        await SucceedAsync(RepeatAsync(Admin, lost));
        await DeliverAsync();

        Assert.Equal(2, Ledger.Requests.Count);
        Assert.Single(Ledger.Booked);
        Assert.Equal("N-1", TextOf(await LineOfAsync(work, "OutsideService"), "acceptanceNumber"));
    }

    /// <summary>Two events ask for the same line at the same time, as after a lease that ended too early.</summary>
    [Fact]
    public async Task TwoWorkersSendALineOnce()
    {
        var connector = await ConnectAsync();
        var work = await AddFourLinesAsync();
        await SendAsync(connector, work);
        await Organization.ExecuteAsync(
            """
            INSERT INTO platform.outbox (id, tenant_id, type, payload, deduplication_key, occurred_at, available_at, attempts)
            SELECT gen_random_uuid(), tenant_id, type, payload, deduplication_key || ':again', occurred_at, available_at, 0
            FROM platform.outbox WHERE tenant_id = $1 AND type = 'ledger.requested'
            """,
            Organization.Id);

        await DeliverAsync(workers: 3);

        Assert.Equal(4, Ledger.Requests.Count);
        Assert.Equal(4, Ledger.Booked.Count);
    }

    [Fact]
    public async Task TwoPeopleWhoSendAtTheSameTimeMakeOneSetOfLines()
    {
        var connector = await ConnectAsync();
        var work = await AddFourLinesAsync();

        var answers = await Task.WhenAll(TrySendAsync(connector, work), TrySendAsync(connector, work));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.Status));
        Assert.Equal([0, 4], answers.Select(answer => answer.Body.GetProperty("added").GetInt32()).Order());
        await DeliverAsync();
        Assert.Equal(4, Ledger.Booked.Count);
    }

    /// <summary>The key of a system ended before the worker came. A new connection of the same system goes on.</summary>
    [Fact]
    public async Task AClosedConnectionSendsNothingAndTheNextOneGoesOn()
    {
        var connector = await ConnectAsync();
        var work = await StartWorkAsync(Machine);
        await AddServiceAsync(work, 900);
        await SendAsync(connector, work);
        await RevokeAsync(connector);
        await DeliverAsync();

        var line = await LineOfAsync(work, "OutsideService");
        Assert.Equal(("Failed", "ConnectionEnded"), (TextOf(line, "state"), TextOf(line, "problem")));
        Assert.Empty(Ledger.Requests);
        Assert.Equal(JsonValueKind.Null, line.GetProperty("nextTryAt").ValueKind);
        Assert.Equal(Refused("ledger.no_connection"), (await RepeatAsync(Admin, line)).Refusal);

        await ConnectAsync();
        await SucceedAsync(RepeatAsync(Admin, line));
        await DeliverAsync();
        Assert.Single(Ledger.Booked);
    }

    /// <summary>One cost never stands in two ledgers.</summary>
    [Fact]
    public async Task WorkStaysInTheLedgerWhereItBegan()
    {
        var work = await AddFourLinesAsync();
        await SendAsync(await ConnectAsync(), work);

        var other = await TrySendAsync(await ConnectAsync("other"), work);

        Assert.Equal(Refused("ledger.other_ledger"), other.Refusal);
    }
}
