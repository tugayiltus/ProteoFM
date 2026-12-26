using System.Runtime.InteropServices;

namespace ProteoFM.Images;

/// <summary>
/// Ignores every signal that asks a program to end, because a decoder that was taken over could send it. The container
/// is stopped from outside with the one that nobody can refuse. There is nothing to finish: the service keeps nothing.
/// </summary>
public sealed class EndlessLifetime : IHostLifetime, IDisposable
{
    private readonly List<PosixSignalRegistration> ignored = [];

    public Task WaitForStartAsync(CancellationToken cancellationToken)
    {
        ignored.AddRange(
            new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGQUIT, PosixSignal.SIGHUP }
                .Select(signal => PosixSignalRegistration.Create(signal, context => context.Cancel = true)));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public void Dispose() => ignored.ForEach(registration => registration.Dispose());
}
