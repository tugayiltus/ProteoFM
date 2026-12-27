using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>Shows the incidents to whoever may open them, and to nobody else.</summary>
public sealed class IncidentReader(ProteoDbContext context, OrganizationAccess access, LocationReader locations)
{
    /// <summary>The latest first.</summary>
    public Task<Page<IncidentItem>> ListAsync(
        ActiveSession active, IncidentFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.HandleIncidents, async (scope, token) =>
        {
            var rows = Within(scope).Where(row => (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && (filter.Severity == null || row.Severity == filter.Severity)
                && (filter.State == null
                    ? filter.IncludesClosed || row.State != IncidentState.Closed
                    : row.State == filter.State));
            var found = await rows.OrderByDescending(row => row.ReportedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<IncidentItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<IncidentDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var row = await Within(grants.Require(Permission.HandleIncidents)).SingleOrDefaultAsync(one => one.Id == id, token)
                ?? throw SecurityRefusals.NotFound();
            return await DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    internal IQueryable<SecurityIncident> Within(AccessScope scope)
    {
        var allowed = scope.FacilityIds;
        return context.SecurityIncidents.AsNoTracking()
            .Where(row => allowed == null || allowed.Contains(row.FacilityId));
    }

    /// <summary>Whether a file is evidence of an incident that the person may open.</summary>
    internal Task<bool> HasFileAsync(AccessScope scope, Guid fileId, CancellationToken cancellationToken) =>
        Within(scope).AnyAsync(
            row => context.SecurityIncidentFiles.Any(file => file.IncidentId == row.Id && file.FileId == fileId),
            cancellationToken);

    /// <summary>Whoever recorded an incident or did something about it does not judge it.</summary>
    internal async Task<bool> TookPartAsync(SecurityIncident row, Guid userId, CancellationToken cancellationToken) =>
        row.ReportedBy == userId || await context.SecurityIncidentEntries.AnyAsync(
            entry => entry.IncidentId == row.Id && entry.CreatedBy == userId
                && (entry.Kind == IncidentEntryKind.Response || entry.Kind == IncidentEntryKind.Resolution),
            cancellationToken);

    internal async Task<IncidentDetails> DescribeAsync(
        SecurityIncident row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var item = (await ToItemsAsync([row], cancellationToken)).Single();
        var entries = await context.SecurityIncidentEntries.AsNoTracking().Where(entry => entry.IncidentId == row.Id)
            .OrderBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id).ToListAsync(cancellationToken);
        var pieces = await context.SecurityIncidentFiles.AsNoTracking().Where(piece => piece.IncidentId == row.Id)
            .OrderBy(piece => piece.CreatedAt).ThenBy(piece => piece.Id).ToListAsync(cancellationToken);
        var fileIds = pieces.Select(piece => piece.FileId).ToList();
        var files = await context.DescribeFiles(context.Files.Where(file => fileIds.Contains(file.Id)))
            .ToDictionaryAsync(file => file.Id, cancellationToken);
        var notices = await context.SecurityIncidentNotices.AsNoTracking().Where(notice => notice.IncidentId == row.Id)
            .OrderBy(notice => notice.SentAt).ToListAsync(cancellationToken);
        var names = await NamesAsync(
            entries.Select(entry => entry.CreatedBy).Concat(pieces.Select(piece => piece.CreatedBy)), cancellationToken);
        var canReview = row.State == IncidentState.Resolved && grants.Supervises(row.FacilityId)
            && !await TookPartAsync(row, userId, cancellationToken);
        return new IncidentDetails(
            row.Id, item, row.Description, row.ResolvedAt, row.ClosedAt,
            [
                .. entries.Select(entry => new IncidentEntryItem(
                    entry.Id, entry.Kind, entry.Text, names.GetValueOrDefault(entry.CreatedBy), entry.CreatedAt)),
            ],
            [
                .. pieces.Select(piece => new IncidentEvidenceItem(
                    piece.Id, piece.FileId is { } fileId ? files.GetValueOrDefault(fileId) : null,
                    names.GetValueOrDefault(piece.CreatedBy), piece.CreatedAt)),
            ],
            [.. notices.Select(notice => new IncidentNoticeItem(notice.Level, notice.Recipients, notice.SentAt))],
            row.NextNoticeAt, canReview, row.Version);
    }

    internal async Task<List<IncidentItem>> ToItemsAsync(List<SecurityIncident> rows, CancellationToken cancellationToken)
    {
        var placeIds = rows.Select(row => row.LocationId ?? row.FacilityId).Distinct().ToList();
        var paths = await locations.PathAsync(placeIds, cancellationToken);
        var facilityIds = rows.Select(row => row.FacilityId).Distinct().ToList();
        var zones = await context.Facilities.Where(row => facilityIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.TimeZone, cancellationToken);
        var names = await NamesAsync(
            rows.Select(row => row.ReportedBy).Concat(rows.Select(row => row.HolderId)), cancellationToken);
        return rows.ConvertAll(row => new IncidentItem(
            row.Id, row.FacilityId, row.LocationId,
            [.. paths[row.LocationId ?? row.FacilityId].Select(step => step.Name)], zones[row.FacilityId], row.Title,
            row.Severity, row.State, row.OccurredAt, row.ReportedAt, names.GetValueOrDefault(row.ReportedBy),
            names.GetValueOrDefault(row.HolderId), row.FirstResponseAt));
    }

    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken)
    {
        var ids = userIds.Distinct().ToList();
        return await context.MemberProfiles.Where(profile => ids.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
    }
}
