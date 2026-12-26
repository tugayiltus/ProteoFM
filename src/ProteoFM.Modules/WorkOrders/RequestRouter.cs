using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Decides about a new request with the newest published rules, and tells later what they decided.</summary>
public sealed class RequestRouter(ProteoDbContext context, RequestForms forms)
{
    /// <summary>
    /// Finds the rule for a new request. Null means that the request waits for the planners as if there were no rules. The
    /// version is read once, so a publication at the same moment counts from the next request on.
    /// </summary>
    /// <param name="userId">The person who asks.</param>
    /// <param name="request">The request, after the check of its place.</param>
    /// <param name="form">Its form, when it has one.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal async Task<Decision?> DecideAsync(
        Guid userId, NewRequest request, RequestForms.CheckedForm? form, CancellationToken cancellationToken)
    {
        var version = await context.RequestRoutingRuleVersions.AsNoTracking().OrderByDescending(row => row.Number)
            .FirstOrDefaultAsync(cancellationToken);
        if (version is null)
        {
            return null;
        }

        var facts = new RoutingFacts(
            request.FacilityId, request.CategoryId, form?.DefinitionId, request.AssetId,
            await forms.DepartmentsOf(userId).ToListAsync(cancellationToken), form?.Answers ?? []);
        return RoutingDecision.Pick(RoutingJson.Read(version.Rules), facts) is { } rule
            ? new Decision(version.Id, rule)
            : null;
    }

    /// <summary>Notes the decision about a new request. It is saved together with it.</summary>
    internal void Add(WorkOrder request, Decision decision) => context.Add(new RequestRoute
    {
        TenantId = request.TenantId,
        WorkOrderId = request.Id,
        RuleVersionId = decision.VersionId,
        RuleId = decision.Rule.Id,
    });

    /// <summary>Which rule decided.</summary>
    /// <param name="VersionId">The version with the rule.</param>
    /// <param name="Rule">The rule.</param>
    internal sealed record Decision(Guid VersionId, RoutingRule Rule);
}
