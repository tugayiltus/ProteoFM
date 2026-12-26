using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ProteoFM.Modules;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Migrator;

/// <summary>The privileged commands of an installation. Text goes to operators and stays in English.</summary>
public static class MigratorCli
{
    public const int Success = 0;
    public const int Failure = 1;
    public const int UsageError = 2;

    private const string Usage =
        """
        Usage:
          migrate
          migrations
          create-tenant --slug <slug> --name <name> --facility-code <code> --facility-name <name>
                        --admin-email <address> --admin-name <name> [--locale <code>] [--time-zone <id>]
          end-sessions --slug <slug> | --all
          invalidate-links --slug <slug> | --all
          verify-domain --slug <slug> --domain <domain>
          continue-trial --slug <slug>
          dead-letters --slug <slug> | --all
          retry-dead-letters --slug <slug> | --all
          set-aside-mail --slug <slug> | --all

        create-tenant reads the administrator password from standard input.
        migrations lists the migrations this version knows. It needs no database.
        """;

    public static async Task<int> RunAsync(
        string[] args, IConfiguration configuration, TextReader input, TextWriter output,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (args is ["migrations"])
        {
            foreach (var id in typeof(MigratorCli).Assembly.GetTypes()
                .Select(type => type.GetCustomAttribute<MigrationAttribute>()?.Id)
                .OfType<string>().Order(StringComparer.Ordinal))
            {
                await output.WriteLineAsync(id);
            }

            return Success;
        }

        await using var services = new ServiceCollection()
            .AddSingleton(configuration)
            .AddLogging()
            .AddProteoModules(ProteoDbContextFactory.MigrationsAssembly)
            .BuildServiceProvider(validateScopes: true);
        await using var scope = services.CreateAsyncScope();

        switch (args.FirstOrDefault())
        {
            case "migrate":
                await scope.ServiceProvider.GetRequiredService<ProteoDbContext>()
                    .Database.MigrateAsync(cancellationToken);
                await output.WriteLineAsync("The database is up to date.");
                return Success;
            case "create-tenant" when ParseTenant(args) is { } request:
                return await CreateTenantAsync(
                    scope.ServiceProvider.GetRequiredService<TenantBootstrapper>(), request, input, output,
                    cancellationToken);
            case "end-sessions" or "invalidate-links" or "dead-letters" or "retry-dead-letters" or "set-aside-mail"
                when args is [_, "--slug", _] or [_, "--all"]:
                return await RunForTenantsAsync(
                    args[0], scope.ServiceProvider, args.ElementAtOrDefault(2), output, cancellationToken);
            case "verify-domain" when args is [_, "--slug", var slug, "--domain", var domain]:
                return await VerifyDomainAsync(scope.ServiceProvider, slug, domain, output, cancellationToken);
            case "continue-trial" when args is [_, "--slug", var slug]:
                return await ContinueTrialAsync(scope.ServiceProvider, slug, output, cancellationToken);
            default:
                await output.WriteLineAsync(Usage);
                return UsageError;
        }
    }

    private static async Task<int> VerifyDomainAsync(
        IServiceProvider services, string slug, string domain, TextWriter output, CancellationToken cancellationToken)
    {
        var tenantId = await services.GetRequiredService<MemberLookup>().FindOrganizationAsync(slug, cancellationToken);
        var routes = tenantId is { } id
            ? await services.GetRequiredService<DomainVerifier>().VerifyAsync(id, domain, cancellationToken)
            : 0;
        await output.WriteLineAsync(routes > 0
            ? $"Verified '{domain}' for organization '{slug}'."
            : $"Organization '{slug}' has no provider for '{domain}'.");
        return routes > 0 ? Success : Failure;
    }

    private static async Task<int> ContinueTrialAsync(
        IServiceProvider services, string slug, TextWriter output, CancellationToken cancellationToken)
    {
        var tenantId = await services.GetRequiredService<MemberLookup>().FindOrganizationAsync(slug, cancellationToken);
        var continues = tenantId is { } id
            && await services.GetRequiredService<TrialContinuation>().ContinueAsync(id, cancellationToken);
        await output.WriteLineAsync(continues
            ? $"Organization '{slug}' goes on without the limits of a trial."
            : $"Organization '{slug}' has no trial.");
        return continues ? Success : Failure;
    }

    private static async Task<int> CreateTenantAsync(
        TenantBootstrapper bootstrapper, TenantBootstrapRequest request, TextReader input, TextWriter output,
        CancellationToken cancellationToken)
    {
        var password = await input.ReadLineAsync(cancellationToken) ?? string.Empty;
        var result = await bootstrapper.CreateAsync(request, password, cancellationToken);
        var (exitCode, message) = result.Outcome switch
        {
            TenantBootstrapOutcome.Created => (Success, $"Created organization '{request.Slug}'."),
            TenantBootstrapOutcome.AlreadyExists =>
                (Success, $"Organization '{request.Slug}' already exists. Nothing was changed."),
            TenantBootstrapOutcome.AccountExists =>
                (Failure, "This e-mail address already has a local account. Use another address."),
            _ => (Failure, $"The administrator account is not valid: {result.Reason}."),
        };
        await output.WriteLineAsync(message);
        return exitCode;
    }

    /// <param name="command">The command to run in each organization.</param>
    /// <param name="services">The services of this run.</param>
    /// <param name="slug">The organization, or null for all of them.</param>
    /// <param name="output">Receives the result.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    private static async Task<int> RunForTenantsAsync(
        string command, IServiceProvider services, string? slug, TextWriter output,
        CancellationToken cancellationToken)
    {
        var tenants = await services.GetRequiredService<ProteoDbContext>().Tenants
            .Where(tenant => slug == null || tenant.Slug == slug)
            .OrderBy(tenant => tenant.Slug)
            .Select(tenant => new { tenant.Id, tenant.Slug })
            .ToListAsync(cancellationToken);
        if (slug is not null && tenants.Count == 0)
        {
            await output.WriteLineAsync($"Organization '{slug}' does not exist.");
            return Failure;
        }

        var deadLetters = services.GetRequiredService<DeadLetterService>();
        var count = 0;
        foreach (var tenant in tenants)
        {
            switch (command)
            {
                case "end-sessions":
                    count += await services.GetRequiredService<SessionTerminator>()
                        .EndAllAsync(tenant.Id, cancellationToken);
                    break;
                case "invalidate-links":
                    count += await services.GetRequiredService<LinkInvalidator>()
                        .InvalidateAllAsync(tenant.Id, cancellationToken);
                    break;
                case "set-aside-mail":
                    count += await deadLetters.SetAsideAsync(tenant.Id, OutboundEvents.Types, cancellationToken);
                    break;
                case "retry-dead-letters":
                    count += await deadLetters.RetryAllAsync(tenant.Id, cancellationToken);
                    break;
                default:
                    foreach (var message in await deadLetters.ListAsync(tenant.Id, cancellationToken))
                    {
                        count++;
                        await output.WriteLineAsync(
                            $"{message.Id} {tenant.Slug} {message.Type} {message.DeadLetteredAt:O} {message.LastError}");
                    }

                    break;
            }
        }

        if (command == "invalidate-links" && slug is null)
        {
            await services.GetRequiredService<LinkInvalidator>().ForgetRegistrationsAsync(cancellationToken);
        }

        await output.WriteLineAsync($"{command}: {count} in {tenants.Count} organizations.");
        return Success;
    }

    private static TenantBootstrapRequest? ParseTenant(string[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 1; index + 1 < args.Length; index += 2)
        {
            values[args[index]] = args[index + 1];
        }

        string[] required =
            ["--slug", "--name", "--facility-code", "--facility-name", "--admin-email", "--admin-name"];
        return required.Any(name => string.IsNullOrWhiteSpace(values.GetValueOrDefault(name)))
            ? null
            : new TenantBootstrapRequest(
                values["--slug"], values["--name"], values["--facility-code"], values["--facility-name"],
                values["--admin-email"], values["--admin-name"], values.GetValueOrDefault("--locale", "en"),
                values.GetValueOrDefault("--time-zone", "UTC"));
    }
}
