using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules;

public static class ModuleServices
{
    private const string ApplicationName = "ProteoFM";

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
        services.AddScoped<MemberLookup>();
        services.AddScoped<CredentialCheck>();
        services.AddScoped<LocalSignInService>();
        services.AddScoped<AccountChanges>();
        services.AddScoped<AccountSecurityService>();
        services.AddScoped<AccountRecoveryService>();
        services.AddScoped<AccountReader>();
        services.AddScoped<ProfileService>();
        services.AddDataProtection().SetApplicationName(ApplicationName);
        services.AddIdentityCore<User>(LocalAccountPolicy.Configure)
            .AddUserStore<ProtectedUserStore>()
            .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(
            options => options.TokenLifespan = LocalAccountPolicy.LinkLifetime);
        return services;
    }

    /// <summary>
    /// Keeps the encryption keys in a directory that every replica of the API and the worker shares. Without
    /// the same keys, one process cannot read what another one encrypted.
    /// </summary>
    public static IServiceCollection AddSharedKeys(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var path = configuration["DataProtection:KeysPath"]
            ?? throw new InvalidOperationException("DataProtection:KeysPath is required.");
        services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(path));
        return services;
    }

    /// <summary>Registers event delivery. Only the worker process calls this.</summary>
    public static IServiceCollection AddOutboxProcessing(this IServiceCollection services)
    {
        services.AddOptions<MailOptions>().BindConfiguration(MailOptions.Section)
            .ValidateDataAnnotations().ValidateOnStart();
        return services
            .AddSingleton<OutboxProcessor>()
            .AddSingleton<SmtpMailSender>()
            .AddScoped<AccountMailer>()
            .AddScoped<IOutboxConsumer, ProfileUpdatedConsumer>()
            .AddScoped<IOutboxConsumer, PasswordResetMail>()
            .AddScoped<IOutboxConsumer, EmailConfirmationMail>()
            .AddScoped<IOutboxConsumer, SecurityChangedMail>();
    }

    public static DbContextOptionsBuilder ConfigureDatabase(
        DbContextOptionsBuilder options, string connectionString, string? migrationsAssembly) => options
        .UseNpgsql(connectionString, npgsql => npgsql
            .MigrationsAssembly(migrationsAssembly)
            .MigrationsHistoryTable("schema_migrations", "migrations"))
        .UseSnakeCaseNamingConvention();
}
