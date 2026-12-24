using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules;

public static class ModuleServices
{
    /// <summary>Registers the services shared by the API, the worker and the migrator.</summary>
    public static IServiceCollection AddProteoModules(
        this IServiceCollection services, string? migrationsAssembly = null)
    {
        services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<TenantContext>();
        services.AddDbContext<ProteoDbContext>((provider, options) => ConfigureDatabase(
            options, provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.ToConnectionString(),
            migrationsAssembly));
        services.AddScoped<ITenantSession, TenantSession>();
        services.AddScoped<EventRecorder>();
        services.AddScoped<IdempotencyGuard>();
        services.AddScoped<DeadLetterService>();
        services.AddScoped<TenantBootstrapper>();
        services.AddScoped<SessionTerminator>();
        services.AddScoped<SessionService>();
        services.AddScoped<LocalSignInService>();
        services.AddScoped<AccountReader>();
        services.AddScoped<ProfileService>();
        services.AddIdentityCore<User>(LocalAccountPolicy.Configure).AddEntityFrameworkStores<ProteoDbContext>();
        return services;
    }

    /// <summary>Registers event delivery. Only the worker process calls this.</summary>
    public static IServiceCollection AddOutboxProcessing(this IServiceCollection services) => services
        .AddSingleton<OutboxProcessor>()
        .AddScoped<IOutboxConsumer, ProfileUpdatedConsumer>();

    public static DbContextOptionsBuilder ConfigureDatabase(
        DbContextOptionsBuilder options, string connectionString, string? migrationsAssembly) => options
        .UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(migrationsAssembly)
            .MigrationsHistoryTable("schema_migrations", "migrations"))
        .UseSnakeCaseNamingConvention();
}
