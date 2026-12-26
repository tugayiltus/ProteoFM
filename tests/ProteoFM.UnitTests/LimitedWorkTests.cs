using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.UnitTests;

public sealed class LimitedWorkTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReturnsTheResultAndPassesOnAFailure()
    {
        using var limited = new LimitedWork(Long, Long);

        Assert.Equal(7, await limited.RunAsync(() => 7, Token));
        await Assert.ThrowsAsync<FormatException>(() => limited.RunAsync<int>(() => throw new FormatException(), Token));
        Assert.Equal(8, await limited.RunAsync(() => 8, Token));
    }

    [Fact]
    public async Task WorkThatTakesTooLongIsRefusedAndKeepsItsTurnUntilItEnds()
    {
        using var limited = new LimitedWork(Short, Short);
        using var release = new ManualResetEventSlim();
        using var ended = new ManualResetEventSlim();

        await AssertBusyAsync(() => limited.RunAsync(
            () =>
            {
                release.Wait(Token);
                ended.Set();
                return 1;
            },
            Token));

        // The first one is still in memory, so the next one does not start.
        var hasStarted = false;
        await AssertBusyAsync(() => limited.RunAsync(() => hasStarted = true, Token));
        Assert.False(hasStarted);

        release.Set();
        ended.Wait(Token);
        using var patient = CancellationTokenSource.CreateLinkedTokenSource(Token);
        patient.CancelAfter(Long);
        while (true)
        {
            try
            {
                Assert.Equal(2, await limited.RunAsync(() => 2, patient.Token));
                break;
            }
            catch (RejectedException) when (!patient.IsCancellationRequested)
            {
                // The turn is given back a moment after the work has ended.
                await Task.Delay(Short, patient.Token);
            }
        }
    }

    private static async Task AssertBusyAsync<T>(Func<Task<T>> run)
    {
        var refusal = await Assert.ThrowsAsync<RejectedException>(run);
        Assert.Equal((RejectionKind.Unavailable, "file.busy"), (refusal.Kind, refusal.Code));
    }
}
