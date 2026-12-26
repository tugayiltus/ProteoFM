using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ProteoFM.Modules;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Worker;

/// <summary>Composes the worker process.</summary>
public static class WorkerHost
{
    public static IHost Build(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        InstallationCheck.Require(builder.Configuration, answersRequests: false);
        builder.Services.AddOptions<WorkerOptions>().BindConfiguration(WorkerOptions.Section);
        builder.Services.AddProteoModules().AddSharedKeys(builder.Configuration).AddFileStorage()
            .AddOutboxProcessing().AddHostedService<OutboxWorker>().AddHostedService<OutboxMonitor>()
            .AddDueSweep().AddHostedService<SweepWorker>()
            .AddFileUpkeep().AddHostedService<FileWorker>().AddHostedService<FileMonitor>();
        return builder.Build();
    }
}
