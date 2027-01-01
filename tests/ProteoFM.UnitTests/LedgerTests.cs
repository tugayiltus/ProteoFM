using Microsoft.Extensions.Options;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Parts;

namespace ProteoFM.UnitTests;

/// <summary>A02 (ADR-0081): the made up ledger that stands in for a real one, and what the lines are made of.</summary>
public sealed class LedgerTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 11, 20);
    private readonly string file = Path.Combine(Path.GetTempPath(), $"ledger-{Guid.NewGuid():N}.jsonl");

    public void Dispose() => File.Delete(file);

    [Fact]
    public async Task TheSameLineIsBookedOnce()
    {
        var ledger = LedgerOf();
        var posting = PostingOf();

        var first = await ledger.BookAsync(posting, TestContext.Current.CancellationToken);
        var again = await LedgerOf().BookAsync(posting, TestContext.Current.CancellationToken);
        var other = await ledger.BookAsync(PostingOf(), TestContext.Current.CancellationToken);

        Assert.Equal("L-000001", first.Number);
        Assert.Equal(first.Number, again.Number);
        Assert.Equal("L-000002", other.Number);
        Assert.Equal(2, (await File.ReadAllLinesAsync(file, TestContext.Current.CancellationToken)).Length);
    }

    [Fact]
    public async Task AnExpenseWithoutACostCentreIsRefusedAndNotKept()
    {
        var answer = await LedgerOf().BookAsync(
            PostingOf() with { CostCentre = null }, TestContext.Current.CancellationToken);

        Assert.Equal((null, LedgerProblem.CostCentreUnknown), (answer.Number, answer.Refusal));
        Assert.Empty(await File.ReadAllLinesAsync(file, TestContext.Current.CancellationToken));
    }

    /// <summary>A02-T: a closed period takes no expense, but a correction that names a line of it.</summary>
    [Fact]
    public async Task AClosedPeriodTakesOnlyACorrectionOfALineInIt()
    {
        var first = await LedgerOf().BookAsync(PostingOf(), TestContext.Current.CancellationToken);
        var closed = LedgerOf(Day);
        var correction = PostingOf() with { Kind = LedgerLineKind.Correction, Amount = -10, Quantity = -1 };

        var expense = await closed.BookAsync(PostingOf(), TestContext.Current.CancellationToken);
        var unnamed = await closed.BookAsync(
            correction with { CorrectsNumber = "L-000009" }, TestContext.Current.CancellationToken);
        var named = await closed.BookAsync(
            correction with { CorrectsNumber = first.Number }, TestContext.Current.CancellationToken);

        Assert.Equal(LedgerProblem.PeriodClosed, expense.Refusal);
        Assert.Equal(LedgerProblem.Rejected, unnamed.Refusal);
        Assert.Equal("L-000002", named.Number);
    }

    [Fact]
    public void ALedgerWithoutAFileIsNotReady() =>
        Assert.False(new FakeLedgerAdapter(Options.Create(new IntegrationOptions())).IsReady);

    [Fact]
    public void EveryUnitOfAPartHasAUnitInTheLedger() =>
        Assert.All(Enum.GetValues<PartUnit>(), unit => Assert.Equal(unit.ToString(), LedgerService.UnitOf(unit).ToString()));

    /// <summary>Costs leave through a connection, so nobody makes one who could not see and manage the costs.</summary>
    [Fact]
    public void WhoeverMakesAConnectionMaySeeAndManageAllCosts()
    {
        foreach (var role in Enum.GetValues<Role>())
        {
            AccessGrant[] grants = [new Grant(role, null)];
            if (AccessRules.IsAllowed(grants, Permission.ManageIntegrations, null))
            {
                Assert.True(AccessRules.IsAllowed(grants, Permission.ManageCosts, null));
                Assert.True(AccessRules.IsAllowed(grants, Permission.ViewStockCosts, null));
            }
        }
    }

    private FakeLedgerAdapter LedgerOf(DateOnly? closedUntil = null) => new(Options.Create(
        new IntegrationOptions { FakeLedgerFile = file, FakeLedgerClosedUntil = closedUntil }));

    private static LedgerPosting PostingOf() => new(
        Guid.NewGuid(), "ledger", "2026-00001", LedgerLineKind.Issue, Day, 1, LedgerUnit.Piece, 10, "EUR", "OPS", null);
}
