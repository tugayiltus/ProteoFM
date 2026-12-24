using Microsoft.Extensions.Configuration;

namespace ProteoFM.Migrator;

internal static class Program
{
    private static Task<int> Main(string[] args) => MigratorCli.RunAsync(
        args, new ConfigurationBuilder().AddEnvironmentVariables().Build(), Console.In, Console.Out,
        CancellationToken.None);
}
