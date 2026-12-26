using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>Decides about a new request with the newest published rules, and tells later what they decided.</summary>
public sealed class RequestRouter(ProteoDbContext context, RequestForms forms, ApprovalSteps steps)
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

    /// <summary>Notes the decision about a new request and its approvers. They are saved together with it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="decision">The rule.</param>
    /// <param name="senderId">The account of the person who asks, or null for a guest.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal Task AddAsync(
        WorkOrder request, Decision decision, Guid? senderId, CancellationToken cancellationToken)
    {
        context.Add(new RequestRoute
        {
            TenantId = request.TenantId,
            WorkOrderId = request.Id,
            RuleVersionId = decision.VersionId,
            RuleId = decision.Rule.Id,
        });
        return steps.AddAsync(request, decision.Rule.Result.Approvers ?? [], senderId, cancellationToken);
    }

    /// <summary>What the rules said about these requests. A request without a rule is missing.</summary>
    internal async Task<IReadOnlyDictionary<Guid, Route>> ReadAsync(
        IReadOnlyCollection<Guid> workOrderIds, CancellationToken cancellationToken)
    {
        var routes = await context.RequestRoutes.AsNoTracking().Where(row => workOrderIds.Contains(row.WorkOrderId))
            .ToListAsync(cancellationToken);
        var versionIds = routes.Select(row => row.RuleVersionId).Distinct().ToList();
        var versions = (await context.RequestRoutingRuleVersions.AsNoTracking().Where(row => versionIds.Contains(row.Id))
            .ToListAsync(cancellationToken)).ToDictionary(row => row.Id, row => (row.Number, Rules: RoutingJson.Read(row.Rules)));
        return routes.ToDictionary(row => row.WorkOrderId, row =>
        {
            var (number, rules) = versions[row.RuleVersionId];
            return new Route(number, rules.Single(rule => rule.Id == row.RuleId));
        });
    }

    /// <summary>What a rule said about a request.</summary>
    /// <param name="Number">The number of the version.</param>
    /// <param name="Rule">The rule.</param>
    internal sealed record Route(int Number, RoutingRule Rule);

    /// <summary>Which rule decided.</summary>
    /// <param name="VersionId">The version with the rule.</param>
    /// <param name="Rule">The rule.</param>
    internal sealed record Decision(Guid VersionId, RoutingRule Rule);
}
