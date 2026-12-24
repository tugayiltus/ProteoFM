using Microsoft.Extensions.Configuration;
using ProteoFM.Migrator;

var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
return await MigratorCli.RunAsync(args, configuration, Console.In, Console.Out, CancellationToken.None);
