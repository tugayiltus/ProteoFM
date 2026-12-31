using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>Shows the obligations, their periods and what came of them.</summary>
public sealed class EnvironmentReader(
    ProteoDbContext context, OrganizationAccess access, FindingReader findings, PersonDirectory people, TimeProvider clock)
{
    /// <summary>By name.</summary>
    public Task<Page<EnvironmentObligationItem>> ListAsync(
        ActiveSession active, EnvironmentObligationFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = await Visible(grants, active.UserId).AsNoTracking()
                .Where(row => (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                    && (filter.Medium == null || row.Medium == filter.Medium))
                .OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(token);
            if (filter.HasMissing is not { } wanted)
            {
                return new Page<EnvironmentObligationItem>(
                    await DescribeAsync([.. rows.Skip(page.Offset).Take(page.Size)], token), rows.Count);
            }

            // Only the calendar knows what is missing, so the database cannot pick these.
            var states = await ReadPeriodsAsync(rows, token);
            var fitting = rows.FindAll(row =>
                states[row.Id].Any(period => period.State is EnvironmentPeriodState.Missing) == wanted);
            return new Page<EnvironmentObligationItem>(
                await DescribeAsync([.. fitting.Skip(page.Offset).Take(page.Size)], token), fitting.Count);
        }, cancellationToken);
    }

    public Task<EnvironmentObligationDetails> ReadAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) => await DescribeAsync(
                await FindAsync(grants, active.UserId, id, token), grants, active.UserId, token),
            cancellationToken);
    }

    /// <summary>The periods that have begun, the latest first. One without a record stands there too.</summary>
    public Task<Page<EnvironmentPeriodItem>> ListPeriodsAsync(
        ActiveSession active, Guid id, EnvironmentPeriodState? state, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var obligation = await FindAsync(grants, active.UserId, id, token);
            var periods = (await ReadPeriodsAsync([obligation], token))[id]
                .Where(period => state is null || period.State == state).Reverse().ToList();
            return new Page<EnvironmentPeriodItem>(
                [.. periods.Skip(page.Offset).Take(page.Size)], periods.Count);
        }, cancellationToken);
    }

    /// <summary>
    /// All obligations of the sites that a person plans for, and elsewhere those that the person or a team of the person
    /// sees to.
    /// </summary>
    internal IQueryable<EnvironmentObligation> Visible(IReadOnlyCollection<AccessGrant> grants, Guid userId)
    {
        var seen = InspectionSight.Of(grants);
        var mine = context.MembershipsOf(userId);
        return context.EnvironmentObligations.Where(row => seen.PlansAll || seen.PlannedIds.Contains(row.FacilityId)
            || ((seen.SeesAll || seen.SeenIds.Contains(row.FacilityId))
                && (mine.Any(id => id == row.ResponsibleId) || context.TeamMembers.Any(
                    member => member.TeamId == row.TeamId && mine.Any(id => id == member.MembershipId)))));
    }

    internal async Task<EnvironmentObligation> FindAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await Visible(grants, userId).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw EnvironmentRefusals.NotFound();

    /// <summary>A document of an obligation at a site of the scope.</summary>
    internal async Task<EnvironmentDocument> FindDocumentAsync(
        AccessScope scope, Guid id, Guid documentId, CancellationToken cancellationToken)
    {
        var document = await context.EnvironmentDocuments.SingleOrDefaultAsync(
            row => row.Id == documentId && row.ObligationId == id, cancellationToken);
        return document is not null && scope.Includes(document.FacilityId)
            ? document
            : throw EnvironmentRefusals.NotFound();
    }

    /// <summary>Whether the file belongs to a document of an obligation that the person sees.</summary>
    internal Task<bool> HasFileAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid fileId, CancellationToken cancellationToken)
    {
        var seen = Visible(grants, userId);
        return context.EnvironmentDocuments.AnyAsync(
            row => row.FileId == fileId && seen.Any(obligation => obligation.Id == row.ObligationId), cancellationToken);
    }

    /// <summary>The person who sees to the obligation, or somebody of the team, and only a technician of the site.</summary>
    internal async Task<bool> IsRecordedByAsync(
        EnvironmentObligation row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        AssignmentRules.IsTechnician(grants, row.FacilityId)
        && await context.MembershipsOf(userId).AnyAsync(
            id => id == row.ResponsibleId || context.TeamMembers.Any(
                member => member.TeamId == row.TeamId && member.MembershipId == id),
            cancellationToken);

    internal async Task<EnvironmentObligationDetails> DescribeAsync(
        EnvironmentObligation row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var item = (await DescribeAsync([row], cancellationToken))[0];
        var thresholds = await context.EnvironmentThresholds.AsNoTracking().Where(limit => limit.ObligationId == row.Id)
            .OrderByDescending(limit => limit.Number).ToListAsync(cancellationToken);
        var documents = await context.EnvironmentDocuments.AsNoTracking().Where(paper => paper.ObligationId == row.Id)
            .OrderByDescending(paper => paper.Id).ToListAsync(cancellationToken);
        var names = await ReadNamesAsync(
            [
                .. thresholds.Select(limit => limit.WrittenBy),
                .. thresholds.Select(limit => limit.DecidedBy).OfType<Guid>(),
                .. documents.Select(paper => paper.CreatedBy),
            ],
            cancellationToken);
        var decides = AccessRules.IsAllowed(grants, Permission.ApproveEnvironmentLimits, row.FacilityId);
        var currentId = thresholds.Find(limit => limit.State is EnvironmentThresholdState.Approved)?.Id;
        return new EnvironmentObligationDetails(
            item,
            thresholds.ConvertAll(limit => new EnvironmentThresholdItem(
                limit.Id, limit.Number, limit.Least, limit.Most, limit.Basis, limit.State, limit.Id == currentId,
                names.GetValueOrDefault(limit.WrittenBy), limit.WrittenAt,
                limit.DecidedBy is { } decidedBy ? names.GetValueOrDefault(decidedBy) : null, limit.DecidedAt,
                limit.RefusalReason,
                decides && limit.State is EnvironmentThresholdState.Draft && limit.WrittenBy != userId)),
            await DescribeAsync(documents, names, row.FacilityId, cancellationToken),
            await ReadBreachesAsync(row.Id, grants, userId, cancellationToken),
            AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId),
            await IsRecordedByAsync(row, grants, userId, cancellationToken));
    }

    /// <summary>Every period that has begun, in its order, for each of the obligations.</summary>
    internal async Task<IReadOnlyDictionary<Guid, IReadOnlyList<EnvironmentPeriodItem>>> ReadPeriodsAsync(
        IReadOnlyCollection<EnvironmentObligation> rows, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ids = rows.Select(row => row.Id).ToList();
        var siteIds = rows.Select(row => row.FacilityId).Distinct().ToList();
        var zones = (await context.Facilities.Where(site => siteIds.Contains(site.Id))
            .Select(site => new { site.Id, site.TimeZone }).ToListAsync(cancellationToken))
            .ToDictionary(site => site.Id, site => TimeZoneInfo.FindSystemTimeZoneById(site.TimeZone));
        var stored = await context.EnvironmentPeriods.AsNoTracking().Where(row => ids.Contains(row.ObligationId))
            .Select(row => new
            {
                Period = row,
                Number = context.EnvironmentThresholds.Where(limit => limit.Id == row.ThresholdId)
                    .Select(limit => (int?)limit.Number).SingleOrDefault(),
                InspectionId = context.Inspections
                    .Where(form => form.EnvironmentPeriodId == row.Id && form.Status != InspectionStatus.Cancelled)
                    .Select(form => (Guid?)form.Id).SingleOrDefault(),
            }).ToListAsync(cancellationToken);
        var names = await ReadNamesAsync(
            [.. stored.Select(row => row.Period.RecordedBy).OfType<Guid>()], cancellationToken);
        var known = stored.ToDictionary(row => (row.Period.ObligationId, row.Period.FirstDay));
        return rows.ToDictionary(row => row.Id, row => (IReadOnlyList<EnvironmentPeriodItem>)
        [
            .. row.SpansUntil(zones[row.FacilityId], now).Select(span =>
            {
                var found = known.GetValueOrDefault((row.Id, span.FirstDay));
                var period = found?.Period;
                var dueAt = period?.DueAt ?? span.DueAt;
                return new EnvironmentPeriodItem(
                    span.FirstDay, span.LastDay, dueAt, StateOf(period, dueAt, now), (period?.RecordedAt ?? now) >= dueAt,
                    period?.Value, row.Unit, found?.Number, period?.RecordedAt,
                    period?.RecordedBy is { } userId ? names.GetValueOrDefault(userId) : null, found?.InspectionId);
            }),
        ]);
    }

    /// <summary>The one place that says where a period stands. Without a record it is never within the limit.</summary>
    internal static EnvironmentPeriodState StateOf(EnvironmentPeriod? period, DateTimeOffset dueAt, DateTimeOffset now) =>
        period?.Outcome switch
        {
            EnvironmentOutcome.Within => EnvironmentPeriodState.Within,
            EnvironmentOutcome.Outside => EnvironmentPeriodState.Outside,
            EnvironmentOutcome.Unjudged => EnvironmentPeriodState.Unjudged,
            _ => now < dueAt ? EnvironmentPeriodState.Waiting : EnvironmentPeriodState.Missing,
        };

    internal static EnvironmentCounts Count(IReadOnlyCollection<EnvironmentPeriodItem> periods)
    {
        int Of(EnvironmentPeriodState state) => periods.Count(period => period.State == state);
        return new EnvironmentCounts(
            periods.Count, Of(EnvironmentPeriodState.Waiting), Of(EnvironmentPeriodState.Missing),
            Of(EnvironmentPeriodState.Within), Of(EnvironmentPeriodState.Outside), Of(EnvironmentPeriodState.Unjudged));
    }

    internal async Task<IReadOnlyList<EnvironmentObligationItem>> DescribeAsync(
        List<EnvironmentObligation> rows, CancellationToken cancellationToken)
    {
        var periods = await ReadPeriodsAsync(rows, cancellationToken);
        var siteIds = rows.Select(row => row.FacilityId).Distinct().ToList();
        var sites = await context.LocationNodes.Where(site => siteIds.Contains(site.Id))
            .ToDictionaryAsync(site => site.Id, site => site.Name, cancellationToken);
        var teamIds = rows.Select(row => row.TeamId).OfType<Guid>().Distinct().ToList();
        var teams = await context.Teams.Where(team => teamIds.Contains(team.Id))
            .ToDictionaryAsync(team => team.Id, team => new EnvironmentTeam(team.Id, team.Name), cancellationToken);
        var persons = (await people.ReadAsync(
            [.. rows.Select(row => row.ResponsibleId).OfType<Guid>().Distinct()], cancellationToken))
            .ToDictionary(person => person.Id);
        var forms = (await context.NewestVersions([.. rows.Select(row => row.ProcedureId).Distinct()])
            .Select(form => new { form.ProcedureId, form.Title, form.Definition }).ToListAsync(cancellationToken))
            .ToDictionary(form => form.ProcedureId, form => (form.Title, Definition: ProcedureJson.Read(form.Definition)));
        return rows.ConvertAll(row =>
        {
            var (title, definition) = forms[row.ProcedureId];
            return new EnvironmentObligationItem(
                row.Id, row.Version, row.FacilityId, sites[row.FacilityId], row.Medium, row.Name, row.Source,
                row.ResponsibleId is { } person ? persons.GetValueOrDefault(person) : null,
                row.TeamId is { } team ? teams.GetValueOrDefault(team) : null, row.ProcedureId, title, row.FieldId,
                FindNumber(definition, row.FieldId, row.Unit)?.Label, row.Unit, row.PeriodUnit, row.PeriodEvery,
                row.StartsOn, row.GraceDays, row.EndsOn, Count(periods[row.Id]));
        });
    }

    /// <summary>The number of a form, or nothing when it is gone or measures in another unit.</summary>
    internal static NumberField? FindNumber(ProcedureDefinition definition, Guid fieldId, string? unit) =>
        definition.Sections.SelectMany(section => section.Fields).OfType<NumberField>()
            .SingleOrDefault(field => field.Id == fieldId && (unit is null || field.Unit == unit));

    /// <summary>The latest first. A case that the person may not see stands there without a way to it.</summary>
    private async Task<IReadOnlyList<EnvironmentBreachItem>> ReadBreachesAsync(
        Guid obligationId, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var seen = findings.Visible(grants, userId);
        return await context.EnvironmentBreaches.Where(row => row.ObligationId == obligationId)
            .OrderByDescending(row => row.Id)
            .Select(row => new EnvironmentBreachItem(
                row.Id, row.Kind,
                context.EnvironmentPeriods.Where(period => period.Id == row.PeriodId)
                    .Select(period => (DateOnly?)period.FirstDay).SingleOrDefault(),
                row.DocumentId, row.CreatedAt,
                context.Findings.Where(finding => finding.Id == row.FindingId).Select(finding => finding.State).Single(),
                seen.Where(finding => finding.Id == row.FindingId).Select(finding => (Guid?)finding.Id)
                    .SingleOrDefault()))
            .ToListAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<EnvironmentDocumentItem>> DescribeAsync(
        List<EnvironmentDocument> documents, Dictionary<Guid, string> names, Guid facilityId,
        CancellationToken cancellationToken)
    {
        var today = (await context.FindZoneAsync(facilityId, cancellationToken)).DayOf(clock.GetUtcNow());
        var fileIds = documents.Select(row => row.FileId).OfType<Guid>().ToList();
        var files = await context.Files.AsNoTracking().Where(row => fileIds.Contains(row.Id)).ToDictionaryAsync(
            row => row.Id, row => new EnvironmentFile(row.Id, row.Name, row.ContentType, row.ScanState), cancellationToken);
        return documents.ConvertAll(row => new EnvironmentDocumentItem(
            row.Id, row.Name, row.DocumentNumber, row.ValidUntil, row.ValidUntil < today, row.RenewsId,
            documents.Find(later => later.RenewsId == row.Id)?.Id,
            row.FileId is { } file ? files.GetValueOrDefault(file) : null, names.GetValueOrDefault(row.CreatedBy),
            row.CreatedAt));
    }

    private Task<Dictionary<Guid, string>> ReadNamesAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        context.MemberProfiles.Where(profile => userIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
}
