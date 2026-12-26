using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class PrintTurnsTests
{
    private static readonly Guid North = Guid.NewGuid();
    private static readonly Guid South = Guid.NewGuid();

    [Fact]
    public async Task AnOrganizationCannotFillTheQueueForTheOthers()
    {
        var cancelled = TestContext.Current.CancellationToken;
        using var turns = new PrintTurns();
        var first = await turns.TakeAsync(North, cancelled);

        var refused = await Assert.ThrowsAsync<RejectedException>(() => turns.TakeAsync(North, cancelled));
        Assert.Equal("file.busy", refused.Code);
        var other = turns.TakeAsync(South, cancelled);
        Assert.False(other.IsCompleted);

        first.Dispose();
        (await other).Dispose();
        (await turns.TakeAsync(North, cancelled)).Dispose();
    }

    [Fact]
    public async Task WhoeverStopsWaitingLeavesThePlace()
    {
        var cancelled = TestContext.Current.CancellationToken;
        using var turns = new PrintTurns();
        var first = await turns.TakeAsync(North, cancelled);
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(cancelled);
        var waiting = turns.TakeAsync(South, gone.Token);

        await gone.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

        first.Dispose();
        (await turns.TakeAsync(South, cancelled)).Dispose();
    }
}
