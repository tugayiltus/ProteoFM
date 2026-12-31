using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

/// <summary>Decides who sees a suggestion. It never shows more than its source and its work show to the same person.</summary>
public sealed class SuggestionAccess(
    ProteoDbContext context, FindingReader findings, MeasurementReader measurements, WorkOrderReader works)
{
    /// <summary>
    /// The suggestions of the sites that the person plans, without those of a sensitive category that they do not handle and
    /// of a type that they may not see.
    /// </summary>
    internal async Task<IQueryable<Suggestion>> VisibleAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) ?? throw Forbidden();
        var isEverywhere = scope.IsWholeOrganization;
        var facilities = scope.FacilityIds ?? [];
        var rows = context.Suggestions.Where(row =>
            (isEverywhere || facilities.Contains(row.FacilityId))
            && (!context.RequestCategories.Any(category => category.Id == row.CategoryId && category.IsSensitive)
                || context.RequestCategoryTeams.Any(link =>
                    link.CategoryId == row.CategoryId && link.FacilityId == row.FacilityId
                    && context.TeamMembers.Any(member => member.TeamId == link.TeamId
                        && context.Memberships.Any(
                            person => person.Id == member.MembershipId && person.UserId == userId)))));
        if (await context.ReadLimitsAsync(userId, cancellationToken) is { } limits)
        {
            var types = limits.ToArray();
            rows = rows.Where(row => row.WorkTypeId == null || types.Contains(row.WorkTypeId.Value));
        }

        if (AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is null)
        {
            rows = rows.Where(row => row.FindingId == null && row.State != SuggestionState.Approved);
        }
        else
        {
            var seenFindings = findings.Visible(grants, userId);
            var seenWorks = works.Visible(grants, userId);
            rows = rows.Where(row =>
                (row.FindingId == null || seenFindings.Any(finding => finding.Id == row.FindingId))
                && (row.State != SuggestionState.Approved || context.SuggestionDecisions.Any(decision =>
                    decision.SuggestionId == row.Id && seenWorks.Any(work => work.Id == decision.WorkOrderId))));
        }

        if (AccessRules.ScopeOf(grants, Permission.ViewAssets) is not { } assets)
        {
            return rows.Where(row => row.AlarmId == null);
        }

        var seenMeters = measurements.Within(assets);
        return rows.Where(row => row.AlarmId == null || context.MeasurementAlarms.Any(
            alarm => alarm.Id == row.AlarmId && seenMeters.Any(meter => meter.Id == alarm.MeterId)));
    }

    /// <summary>The work, when this person sees it.</summary>
    internal async Task<SuggestionWork?> FindWorkAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken)
    {
        if (AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is null)
        {
            return null;
        }

        var row = await works.Visible(grants, userId).Where(work => work.Id == id)
            .Select(work => new { work.Year, work.Sequence }).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : new SuggestionWork(id, WorkOrder.NumberOf(row.Year, row.Sequence));
    }

    /// <summary>Whether the picture belongs to a suggestion that the person sees.</summary>
    internal async Task<bool> HasFileAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid fileId, CancellationToken cancellationToken) =>
        AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is not null
        && await (await VisibleAsync(grants, userId, cancellationToken))
            .AnyAsync(row => row.FileId == fileId, cancellationToken);

    /// <summary>What the person sees of work, for the grounds.</summary>
    internal IQueryable<WorkOrder> WorksOf(IReadOnlyCollection<AccessGrant> grants, Guid userId) =>
        AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) is null
            ? context.WorkOrders.Where(_ => false)
            : works.Visible(grants, userId);

    internal static RejectedException Forbidden() => new(RejectionKind.Forbidden, "auth.forbidden");
}
