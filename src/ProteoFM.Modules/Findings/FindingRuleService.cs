using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Findings;

/// <param name="Version">Zero until somebody chooses for the first time.</param>
public sealed record FindingRuleItem(AutomaticWork AutomaticWork, int Version);

/// <param name="Version">The version that the person saw.</param>
public sealed record FindingRuleChange([property: JsonRequired] int Version, [property: JsonRequired] AutomaticWork AutomaticWork);

/// <summary>Keeps the rule for automatic corrective work.</summary>
public sealed class FindingRuleService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    public Task<FindingRuleItem> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.ManageOrgSettings,
            async token => Describe(await context.FindingRules.AsNoTracking().SingleOrDefaultAsync(token)),
            cancellationToken);

    /// <summary>Holds for every inspection that is handed in from now on.</summary>
    public Task<FindingRuleItem> ChangeAsync(
        ActiveSession active, FindingRuleChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        if (!Enum.IsDefined(change.AutomaticWork))
        {
            throw FieldChecks.NotSupported("automaticWork");
        }

        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageOrgSettings, token);
            if (!scope.IsWholeOrganization)
            {
                throw FindingRefusals.Forbidden();
            }

            var rule = await context.FindingRules.SingleOrDefaultAsync(token);
            if (Describe(rule).Version != change.Version)
            {
                throw FindingRefusals.Outdated();
            }

            if (rule is null)
            {
                rule = new FindingRule
                {
                    TenantId = active.TenantId,
                    AutomaticWork = change.AutomaticWork,
                    ChangedBy = active.UserId,
                    ChangedAt = clock.GetUtcNow(),
                };
                context.Add(rule);
            }
            else
            {
                rule.AutomaticWork = change.AutomaticWork;
                rule.ChangedBy = active.UserId;
                rule.ChangedAt = clock.GetUtcNow();
                rule.Version++;
            }

            events.Audit(
                "finding_rule.changed", FindingRule.Subject, active.TenantId, active.UserId,
                new { AutomaticWork = change.AutomaticWork.ToString() });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return Describe(rule);
        }, cancellationToken);
    }

    private static FindingRuleItem Describe(FindingRule? rule) =>
        rule is null ? new FindingRuleItem(AutomaticWork.Never, 0) : new FindingRuleItem(rule.AutomaticWork, rule.Version);
}
