using Microsoft.Extensions.Hosting;

namespace ProteoFM.Worker;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        using var host = WorkerHost.Build(args);
        await host.RunAsync();
    }
}
