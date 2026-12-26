using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Files;

/// <summary>
/// Runs heavy work one piece after the other, and stops waiting for it after a while. Native code cannot be broken off,
/// so work that takes too long keeps its turn until it ends. That way there is never more than one in memory.
/// </summary>
/// <param name="longestWait">How long somebody waits for their turn.</param>
/// <param name="longestRun">How long somebody waits for the work itself.</param>
public sealed class LimitedWork(TimeSpan longestWait, TimeSpan longestRun) : IDisposable
{
    private readonly SemaphoreSlim turn = new(1);

    public async Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken)
    {
        if (!await turn.WaitAsync(longestWait, cancellationToken))
        {
            throw Busy();
        }

        // Not tied to the caller: the turn is free only when the work has really ended.
        var run = Task.Run(
            () =>
            {
                try
                {
                    return work();
                }
                finally
                {
                    turn.Release();
                }
            },
            CancellationToken.None);
        try
        {
            return await run.WaitAsync(longestRun, cancellationToken);
        }
        catch (TimeoutException)
        {
            throw Busy();
        }
    }

    public void Dispose() => turn.Dispose();

    private static RejectedException Busy() => new(RejectionKind.Unavailable, "file.busy");
}
