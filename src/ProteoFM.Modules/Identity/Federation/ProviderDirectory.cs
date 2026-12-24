using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>One revision of a provider's configuration.</summary>
public sealed record FederatedProvider(
    Guid Id, Guid TenantId, AuthProviderKind Kind, int Revision, bool IsEnabled, string AuthorityKey,
    ProviderSettings Settings, byte[]? ProtectedSecret)
{
    internal static FederatedProvider From(AuthProvider row) => new(
        row.Id, row.TenantId, row.Kind, row.Revision, row.IsEnabled, row.AuthorityKey,
        ProviderSettings.Parse(row.Settings), row.ProtectedSecret);
}

/// <summary>What a person sees on the sign-in screen.</summary>
public sealed record ProviderChoice(Guid Id, AuthProviderKind Kind, string Name);

/// <summary>Finds providers for people who have not signed in yet.</summary>
public sealed class ProviderDirectory(ProteoDbContext context, ITenantSession session, MemberLookup members)
{
    public Task<FederatedProvider?> FindAsync(Guid providerId, CancellationToken cancellationToken) =>
        session.LookUpAsync(
            LookupKey.ProviderId(providerId),
            async token => await context.AuthProviders.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == providerId, token) is { } row
                ? FederatedProvider.From(row)
                : null,
            cancellationToken);

    /// <summary>
    /// Lists the providers of an address, the default one first. The answer depends on the domain alone, so it
    /// never tells whether the person exists.
    /// </summary>
    public async Task<IReadOnlyList<ProviderChoice>> DiscoverAsync(
        string organization, string? email, CancellationToken cancellationToken)
    {
        if (await members.FindOrganizationAsync(organization, cancellationToken) is not { } tenantId)
        {
            return [];
        }

        var domain = EmailDomain.Normalize(email?.Split('@')[^1]);
        return await session.ExecuteAsync(new TenantScope(tenantId, null), async token => await context.AuthProviders
            .Where(row => row.IsEnabled)
            .Select(row => new
            {
                Choice = new ProviderChoice(row.Id, row.Kind, row.Name),
                row.Name,
                HasDomains = context.AuthProviderDomains.Any(item => item.ProviderId == row.Id),
                Route = context.AuthProviderDomains
                    .Where(item => item.ProviderId == row.Id && item.Domain == domain && item.VerifiedAt != null)
                    .Select(item => (bool?)item.IsDefault).SingleOrDefault(),
            })
            .Where(row => row.Route != null || !row.HasDomains)
            .OrderBy(row => row.Route == true ? 0 : row.Route == false ? 1 : 2).ThenBy(row => row.Name)
            .Select(row => row.Choice).ToListAsync(token), cancellationToken);
    }
}

/// <summary>The part of an e-mail address that routes a person to a provider.</summary>
public static partial class EmailDomain
{
    private const int MaxLength = 253;

    /// <returns>The domain in lower-case ASCII, or null when it is not one.</returns>
    public static string? Normalize(string? domain)
    {
        if (string.IsNullOrWhiteSpace(domain) || domain.Length > MaxLength)
        {
            return null;
        }

        try
        {
            var ascii = new IdnMapping().GetAscii(domain.Trim()).ToLowerInvariant();
            return ascii.Length <= MaxLength && Pattern().IsMatch(ascii) ? ascii : null;
        }
        catch (ArgumentException)
        {
            // GetAscii has no form that reports a bad name without an exception.
            return null;
        }
    }

    [GeneratedRegex(@"\A([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\z")]
    private static partial Regex Pattern();
}
