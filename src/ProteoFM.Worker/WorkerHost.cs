using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ProteoFM.Modules;

namespace ProteoFM.Worker;

/// <summary>Composes the worker process.</summary>
public static class WorkerHost
{
    public static IHost Build(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.AddOptions<WorkerOptions>().BindConfiguration(WorkerOptions.Section);
        builder.Services.AddProteoModules().AddSharedKeys(builder.Configuration).AddFileStorage()
            .AddOutboxProcessing().AddHostedService<OutboxWorker>().AddHostedService<OutboxMonitor>()
            .AddDueSweep().AddHostedService<SweepWorker>()
            .AddFileUpkeep().AddHostedService<FileWorker>().AddHostedService<FileMonitor>();
        return builder.Build();
    }
}
