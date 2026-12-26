using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Controls;

/// <summary>Shows the certificates to people who may see the asset.</summary>
public sealed class CertificateReader(
    ProteoDbContext context, OrganizationAccess access, ControlAssets assets, TimeProvider clock)
{
    /// <summary>How far ahead the list of what ends soon looks when nobody says.</summary>
    public const int UsualDays = 60;

    private const int MostDays = 365;

    /// <summary>By name.</summary>
    public Task<Page<CertificateItem>> ListAsync(
        ActiveSession active, Guid? facilityId, Guid? assetId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var rows = Within(scope, facilityId, assetId);
            var found = await rows.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size)
                .ToListAsync(token);
            return new Page<CertificateItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// What ends within some days, or has ended without a renewal, for assets in use. A renewal always ends later, so the
    /// last day of all versions is the one of the newest.
    /// </summary>
    public Task<Page<CertificateItem>> ListExpiringAsync(
        ActiveSession active, int days, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (days is < 0 or > MostDays)
        {
            throw FieldChecks.NotSupported("days");
        }

        var limit = Today.AddDays(days);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var rows = Within(scope, facilityId)
                .Where(row => context.Assets.Any(asset => asset.Id == row.AssetId && asset.IsActive))
                .Select(row => new
                {
                    Certificate = row,
                    Until = context.CertificateVersions.Where(version => version.CertificateId == row.Id)
                        .Max(version => version.ValidUntil),
                })
                .Where(row => row.Until <= limit);
            var found = await rows.OrderBy(row => row.Until).ThenBy(row => row.Certificate.Id)
                .Select(row => row.Certificate).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<CertificateItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<CertificateItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ViewAssets,
            async (scope, token) => await DescribeAsync(await FindAsync(scope, id, token), token), cancellationToken);

    internal async Task<Certificate> FindAsync(AccessScope scope, Guid id, CancellationToken cancellationToken) =>
        await Within(scope).SingleOrDefaultAsync(row => row.Id == id, cancellationToken) ?? throw ControlRefusals.NotFound();

    /// <summary>Whether the file belongs to a certificate that the person sees.</summary>
    internal Task<bool> HasFileAsync(AccessScope scope, Guid fileId, CancellationToken cancellationToken)
    {
        var seen = Within(scope);
        return context.CertificateVersions.AnyAsync(
            row => row.FileId == fileId && seen.Any(certificate => certificate.Id == row.CertificateId), cancellationToken);
    }

    /// <summary>The version of a certificate that the person sees.</summary>
    internal async Task<CertificateVersion> FindVersionAsync(
        AccessScope scope, Guid id, Guid versionId, CancellationToken cancellationToken)
    {
        await FindAsync(scope, id, cancellationToken);
        var version = await context.CertificateVersions
            .SingleOrDefaultAsync(row => row.Id == versionId && row.CertificateId == id, cancellationToken)
            ?? throw ControlRefusals.NotFound();
        return version.FileId is null ? version : throw new RejectedException(RejectionKind.Conflict, "certificate.has_file");
    }

    internal Task HoldAsync(Guid id, CancellationToken cancellationToken) => context.Database.ExecuteSqlAsync(
        $"SELECT 1 FROM org.certificates WHERE id = {id} FOR UPDATE", cancellationToken);

    internal async Task<CertificateItem> DescribeAsync(Certificate certificate, CancellationToken cancellationToken) =>
        (await DescribeAsync([certificate], cancellationToken))[0];

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    private IQueryable<Certificate> Within(AccessScope scope, Guid? facilityId = null, Guid? assetId = null)
    {
        var places = assets.Within(scope, facilityId, assetId);
        return context.Certificates.AsNoTracking().Where(row => places.Any(asset => asset.Id == row.AssetId));
    }

    private async Task<IReadOnlyList<CertificateItem>> DescribeAsync(
        List<Certificate> certificates, CancellationToken cancellationToken)
    {
        var today = Today;
        var ids = certificates.ConvertAll(row => row.Id);
        var places = await assets.ReadAsync([.. certificates.Select(row => row.AssetId).Distinct()], cancellationToken);
        var versions = await context.CertificateVersions.AsNoTracking().Where(row => ids.Contains(row.CertificateId))
            .OrderByDescending(row => row.Number).ToListAsync(cancellationToken);
        var fileIds = versions.Select(row => row.FileId).OfType<Guid>().ToList();
        var files = await context.Files.AsNoTracking().Where(row => fileIds.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new CertificateFile(row.Id, row.Name, row.ContentType, row.ScanState), cancellationToken);
        var users = await assets.ReadUsersAsync([.. versions.Select(row => row.CreatedBy).Distinct()], cancellationToken);
        var described = versions.ToLookup(row => row.CertificateId, row => new CertificateVersionItem(
            row.Id, row.Number, row.DocumentNumber, row.Issuer, row.ValidFrom, row.ValidUntil, StateOf(row, today),
            row.FileId is { } file ? files.GetValueOrDefault(file) : null, users.GetValueOrDefault(row.CreatedBy),
            row.CreatedAt));
        return certificates.ConvertAll(row =>
        {
            var (reference, facilityId) = places[row.AssetId];
            var own = described[row.Id].ToList();
            var state = own.Exists(version => version.State == CertificateState.Valid)
                ? CertificateState.Valid
                : own[0].State;
            return new CertificateItem(
                row.Id, row.Version, reference, facilityId, row.Name, state, own[0].ValidUntil, own);
        });
    }

    private static CertificateState StateOf(CertificateVersion version, DateOnly today) =>
        version.ValidUntil < today ? CertificateState.Ended
        : version.ValidFrom > today ? CertificateState.Upcoming
        : CertificateState.Valid;
}
