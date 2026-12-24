using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Federation;

public sealed record NewProvider(AuthProviderKind Kind, string Name, ProviderSettings Settings, string? Secret);

/// <param name="Name">What people see on the sign-in screen.</param>
/// <param name="Settings">The complete new settings.</param>
/// <param name="Secret">A new secret, or null to keep the stored one while the target stays the same.</param>
/// <param name="Revision">The revision that the administrator edited.</param>
public sealed record ProviderChange(string Name, ProviderSettings Settings, string? Secret, int Revision);

public sealed record ProviderDomain(string Domain, bool IsDefault, bool IsVerified);

public sealed record ProviderView(
    Guid Id, AuthProviderKind Kind, string Name, ProviderSettings Settings, bool HasSecret, bool IsEnabled,
    bool IsTested, int Revision, DateTimeOffset? LastSuccessAt, IReadOnlyList<ProviderDomain> Domains);

/// <param name="Passed">Whether the provider can be enabled.</param>
/// <param name="Code">Names the problem. It never contains anything the provider answered.</param>
/// <param name="Sample">What a sign-in of the sample person would bring, if the directory knows the person.</param>
public sealed record ProviderTestResult(bool Passed, string? Code, ProviderSample? Sample = null);

public sealed record ProviderSample(string SubjectId, string? Email, string? DisplayName);

public sealed record ProviderEvent(
    Guid Id, string Action, Guid? ActorUserId, DateTimeOffset OccurredAt);

/// <summary>Lets organization administrators run their identity providers without a restart.</summary>
public sealed class ProviderAdministration(
    ProteoDbContext context, OrganizationAccess access, ApprovedDestinations destinations, ProviderSecrets secrets,
    OidcMetadata oidc, LdapDirectory ldap, EventRecorder events, TimeProvider clock)
{
    private const string Subject = "auth_provider";
    private const string Duplicate = "provider.duplicate";
    private const int EventLimit = 100;

    public Task<IReadOnlyList<ProviderView>> ListAsync(ActiveSession active, CancellationToken cancellationToken) =>
        RunAsync(active, token => ReadAsync(id: null, token), cancellationToken);

    public Task<ProviderView> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        RunAsync(active, token => ReadOneAsync(id, token), cancellationToken);

    public Task<ProviderView> CreateAsync(
        ActiveSession active, NewProvider request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(active, async token =>
        {
            Require(ProviderValidation.Check(request.Kind, request.Name, request.Settings, destinations));
            var id = Guid.CreateVersion7();
            context.Add(new AuthProvider
            {
                Id = id,
                TenantId = active.TenantId,
                Kind = request.Kind,
                Name = request.Name.Trim(),
                AuthorityKey = request.Settings.InitialAuthorityKey(id),
                Settings = request.Settings.ToJson(),
                ProtectedSecret = Protect(active.TenantId, id, request.Secret),
                CreatedAt = clock.GetUtcNow(),
            });
            events.Audit("provider.created", Subject, id, active.UserId);
            await context.SaveOrRejectAsync(Duplicate, token);
            return await ReadOneAsync(id, token);
        }, cancellationToken);
    }

    /// <summary>Stores a new revision. It is off until it has passed its own test.</summary>
    public Task<ProviderView> UpdateAsync(
        ActiveSession active, Guid id, ProviderChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return RunAsync(active, async token =>
        {
            var provider = await FindAsync(id, token);
            Require(ProviderValidation.Check(provider.Kind, change.Name, change.Settings, destinations));
            if (provider.Revision != change.Revision)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            // A secret must never reach a target that it was not entered for.
            var keepsTarget = ProviderSettings.Parse(provider.Settings).SecretTarget == change.Settings.SecretTarget;
            if (!string.IsNullOrEmpty(change.Secret) || !keepsTarget)
            {
                provider.ProtectedSecret = Protect(active.TenantId, id, change.Secret);
            }

            provider.Name = change.Name.Trim();
            provider.AuthorityKey = change.Settings.InitialAuthorityKey(id);
            provider.Settings = change.Settings.ToJson();
            provider.IsEnabled = false;
            provider.TestedRevision = null;
            provider.Revision++;
            events.Audit("provider.updated", Subject, id, active.UserId, new { provider.Revision });
            await context.SaveOrRejectAsync(Duplicate, token);
            return await ReadOneAsync(id, token);
        }, cancellationToken);
    }

    /// <summary>Tries the stored configuration. A pass counts for exactly the revision that was tried.</summary>
    public async Task<ProviderTestResult> TestAsync(
        ActiveSession active, Guid id, Uri callback, string? sampleLogin, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        var provider = await RunAsync(
            active, async token => FederatedProvider.From(await FindAsync(id, token)), cancellationToken);

        // No transaction stays open while another server answers.
        var (code, authorityKey, sample) = provider.ProtectedSecret is { } secret
            ? await TryAsync(
                provider, secrets.Unprotect(active.TenantId, id, secret), callback, sampleLogin, cancellationToken)
            : ("secret_missing", null, null);
        return await RunAsync(active, async token =>
        {
            var row = await context.AuthProviders
                .FromSql($"SELECT * FROM identity.auth_providers WHERE id = {id} FOR UPDATE")
                .SingleOrDefaultAsync(token);
            if (row?.Revision != provider.Revision)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (code is null)
            {
                row.TestedRevision = provider.Revision;
                row.AuthorityKey = authorityKey!;
            }

            events.Audit(
                code is null ? "provider.test_passed" : "provider.test_failed", Subject, id, active.UserId,
                new { provider.Revision, code });
            await context.SaveOrRejectAsync(Duplicate, token);
            return new ProviderTestResult(code is null, code, sample);
        }, cancellationToken);
    }

    public Task EnableAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        SwitchAsync(active, id, isEnabled: true, cancellationToken);

    /// <summary>Stops new sign-ins. Running sessions go on until <see cref="EndSessionsAsync"/> ends them.</summary>
    public Task DisableAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        SwitchAsync(active, id, isEnabled: false, cancellationToken);

    /// <returns>The number of ended sessions.</returns>
    public Task<int> EndSessionsAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return RunAsync(active, async token =>
        {
            await FindAsync(id, token);
            var ended = await context.Sessions.Where(row => row.ProviderId == id).ExecuteDeleteAsync(token);
            events.Audit("provider.sessions_ended", Subject, id, active.UserId, new { ended });
            await context.SaveChangesAsync(token);
            return ended;
        }, cancellationToken);
    }

    /// <summary>Routes a domain to a provider once the deployment operator has verified the domain.</summary>
    public Task SetDomainAsync(
        ActiveSession active, Guid id, string domain, bool isDefault, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return RunAsync(active, async token =>
        {
            var name = RequireDomain(domain);
            await FindAsync(id, token);
            var routes = await context.AuthProviderDomains.Where(row => row.Domain == name).ToListAsync(token);
            if (routes.SingleOrDefault(row => row.ProviderId == id) is { } route)
            {
                route.IsDefault = isDefault;
            }
            else
            {
                context.Add(new AuthProviderDomain
                {
                    TenantId = active.TenantId,
                    ProviderId = id,
                    Domain = name,
                    IsDefault = isDefault,
                    VerifiedAt = routes.Select(row => row.VerifiedAt).FirstOrDefault(value => value is not null),
                });
            }

            events.Audit("provider.domain_set", Subject, id, active.UserId, new { domain = name, isDefault });
            await context.SaveOrRejectAsync("provider.domain_has_default", token);
            return true;
        }, cancellationToken);
    }

    public Task RemoveDomainAsync(ActiveSession active, Guid id, string domain, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return RunAsync(active, async token =>
        {
            var name = RequireDomain(domain);
            if (await context.AuthProviderDomains.Where(row => row.ProviderId == id && row.Domain == name)
                .ExecuteDeleteAsync(token) == 0)
            {
                throw NotFound();
            }

            events.Audit("provider.domain_removed", Subject, id, active.UserId, new { domain = name });
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    /// <summary>Reads the latest changes and tests of a provider.</summary>
    public Task<IReadOnlyList<ProviderEvent>> ListEventsAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        RunAsync<IReadOnlyList<ProviderEvent>>(active, async token =>
        {
            await FindAsync(id, token);
            return await context.AuditEvents.Where(row => row.SubjectType == Subject && row.SubjectId == id)
                .OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id).Take(EventLimit)
                .Select(row => new ProviderEvent(row.Id, row.Action, row.ActorUserId, row.OccurredAt))
                .ToListAsync(token);
        }, cancellationToken);

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    private static void Require(Dictionary<string, string[]> errors)
    {
        if (errors.Count > 0)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed") { Errors = errors };
        }
    }

    private static string RequireDomain(string domain)
    {
        var name = EmailDomain.Normalize(domain);
        Require(name is null ? new Dictionary<string, string[]> { ["domain"] = ["invalid"] } : []);
        return name!;
    }

    private Task<T> RunAsync<T>(
        ActiveSession active, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageOrgSettings, work, cancellationToken);

    private Task<bool> SwitchAsync(ActiveSession active, Guid id, bool isEnabled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return RunAsync(active, async token =>
        {
            var provider = await FindAsync(id, token);
            if (isEnabled && provider.TestedRevision != provider.Revision)
            {
                throw new RejectedException(RejectionKind.Conflict, "provider.not_tested");
            }

            if (provider.IsEnabled != isEnabled)
            {
                provider.IsEnabled = isEnabled;
                events.Audit(isEnabled ? "provider.enabled" : "provider.disabled", Subject, id, active.UserId);
                await context.SaveOrRejectAsync(Duplicate, token);
            }

            return true;
        }, cancellationToken);
    }

    private async Task<(string? Code, string? AuthorityKey, ProviderSample? Sample)> TryAsync(
        FederatedProvider provider, string secret, Uri callback, string? sampleLogin,
        CancellationToken cancellationToken)
    {
        if (provider.Settings.Ldap is null)
        {
            return (await oidc.TestAsync(provider.Settings.Oidc!, secret, callback, cancellationToken),
                provider.AuthorityKey, null);
        }

        var result = await ldap.TestAsync(provider, secret, sampleLogin, cancellationToken);
        return (result.Code, result.AuthorityKey, result.Sample is { IsUsable: true } person
            ? new ProviderSample(person.SubjectId, person.Email, person.DisplayName)
            : null);
    }

    private byte[]? Protect(Guid tenantId, Guid id, string? secret) =>
        string.IsNullOrEmpty(secret) ? null : secrets.Protect(tenantId, id, secret);

    private async Task<AuthProvider> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await context.AuthProviders.SingleOrDefaultAsync(row => row.Id == id, cancellationToken) ?? throw NotFound();

    private async Task<ProviderView> ReadOneAsync(Guid id, CancellationToken cancellationToken) =>
        (await ReadAsync(id, cancellationToken)).SingleOrDefault() ?? throw NotFound();

    private async Task<IReadOnlyList<ProviderView>> ReadAsync(Guid? id, CancellationToken cancellationToken)
    {
        var domains = await context.AuthProviderDomains.Where(row => id == null || row.ProviderId == id)
            .OrderBy(row => row.Domain).AsNoTracking().ToListAsync(cancellationToken);
        var providers = await context.AuthProviders.Where(row => id == null || row.Id == id)
            .OrderBy(row => row.Name).ThenBy(row => row.Id).AsNoTracking().ToListAsync(cancellationToken);
        return [.. providers.Select(row => new ProviderView(
            row.Id, row.Kind, row.Name, ProviderSettings.Parse(row.Settings), row.ProtectedSecret is not null,
            row.IsEnabled, row.TestedRevision == row.Revision, row.Revision, row.LastSuccessAt,
            [.. domains.Where(item => item.ProviderId == row.Id)
                .Select(item => new ProviderDomain(item.Domain, item.IsDefault, item.VerifiedAt is not null))]))];
    }
}
