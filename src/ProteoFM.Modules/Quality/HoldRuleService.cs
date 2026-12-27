using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Quality;

/// <summary>Keeps the rule of a procedure that holds a batch. Whoever writes the procedures sets it.</summary>
public sealed class HoldRuleService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    public Task<HoldRuleItem> ReadAsync(ActiveSession active, Guid procedureId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await RequireProcedureAsync(procedureId, token);
            return Describe(await context.HoldRules.AsNoTracking()
                .SingleOrDefaultAsync(row => row.ProcedureId == procedureId, token));
        }, cancellationToken);

    /// <summary>Holds for every inspection that is handed in from now on.</summary>
    public Task<HoldRuleItem> ChangeAsync(
        ActiveSession active, Guid procedureId, HoldRuleChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageCategories, token);
            if (!scope.IsWholeOrganization)
            {
                throw QualityHoldRefusals.Forbidden();
            }

            await RequireProcedureAsync(procedureId, token);
            await RequireFieldsAsync(procedureId, change, token);
            var rule = await context.HoldRules.SingleOrDefaultAsync(row => row.ProcedureId == procedureId, token);
            if (Describe(rule).Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (rule is null)
            {
                rule = new HoldRule
                {
                    TenantId = active.TenantId,
                    ProcedureId = procedureId,
                    Trigger = change.Trigger,
                    BatchFieldId = change.BatchFieldId,
                    ProductFieldId = change.ProductFieldId,
                    IsolationTitle = change.IsolationTitle!.Trim(),
                    ChangedBy = active.UserId,
                    ChangedAt = clock.GetUtcNow(),
                };
                context.Add(rule);
            }
            else
            {
                rule.Trigger = change.Trigger;
                rule.BatchFieldId = change.BatchFieldId;
                rule.ProductFieldId = change.ProductFieldId;
                rule.IsolationTitle = change.IsolationTitle!.Trim();
                rule.ChangedBy = active.UserId;
                rule.ChangedAt = clock.GetUtcNow();
                rule.Version++;
            }

            events.Audit(
                "hold_rule.changed", HoldRule.Subject, procedureId, active.UserId,
                new { Trigger = change.Trigger.ToString() });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return Describe(rule);
        }, cancellationToken);
    }

    private static void Validate(HoldRuleChange change)
    {
        if (!Enum.IsDefined(change.Trigger))
        {
            throw FieldChecks.NotSupported("trigger");
        }

        var errors = new Dictionary<string, string[]>();
        errors.CheckText("isolationTitle", change.IsolationTitle, Lengths.Name);
        if (errors.Count > 0)
        {
            throw new RejectedException(RejectionKind.Invalid, "validation.failed") { Errors = errors };
        }
    }

    private static HoldRuleItem Describe(HoldRule? rule) => rule is null
        ? new HoldRuleItem(AutomaticWork.Never, null, null, null, 0)
        : new HoldRuleItem(rule.Trigger, rule.BatchFieldId, rule.ProductFieldId, rule.IsolationTitle, rule.Version);

    private async Task RequireProcedureAsync(Guid procedureId, CancellationToken cancellationToken)
    {
        if (!await context.Procedures.AnyAsync(row => row.Id == procedureId, cancellationToken))
        {
            throw QualityHoldRefusals.NotFound();
        }
    }

    /// <summary>A name of a batch is a text, typed or scanned.</summary>
    private async Task RequireFieldsAsync(Guid procedureId, HoldRuleChange change, CancellationToken cancellationToken)
    {
        var definition = await context.PublishedProcedures.Where(version => version.ProcedureId == procedureId)
            .OrderByDescending(version => version.Number).Select(version => version.Definition)
            .FirstOrDefaultAsync(cancellationToken);
        var names = definition is null
            ? []
            : ProcedureJson.Read(definition).Sections.SelectMany(section => section.Fields)
                .Where(field => field is TextField or BarcodeField).Select(field => field.Id).ToHashSet();
        if (!names.Contains(change.BatchFieldId))
        {
            throw FieldChecks.NotSupported("batchFieldId");
        }

        if (change.ProductFieldId is { } productFieldId && !names.Contains(productFieldId))
        {
            throw FieldChecks.NotSupported("productFieldId");
        }
    }
}
