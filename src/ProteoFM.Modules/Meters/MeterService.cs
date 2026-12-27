using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Meters;

/// <summary>Keeps the meters and their rules. Whoever plans work at the site of the asset may do it.</summary>
public sealed class MeterService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, AssignmentRules assignments, MeterReader reader,
    MeterWriter writer, MeterSettlement settlement, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const int LongestUnit = 20;

    public Task<MeterDetails> CreateAsync(
        ActiveSession active, NewMeter request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var errors = request.Terms.Check(now);
        errors.CheckText("unit", request.Unit, LongestUnit);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = AccessRules.ScopeOf(
                await context.HoldGrantsAsync(active, token), Permission.ManageWorkOrders)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            await RequireReadersAsync(request.Terms, await RequireAssetAsync(scope, request.AssetId, token), token);
            var due = request.Terms.NextReadingAt.ToUniversalTime();
            var meter = new Meter
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = request.AssetId,
                Name = request.Terms.Name.Trim(),
                Unit = request.Unit.Trim(),
                Kind = request.Kind,
                IntervalDays = request.Terms.IntervalDays,
                ReadingTitle = request.Terms.ReadingTitle.Trim(),
                ReadingWorkTypeId = request.Terms.ReadingWorkTypeId,
                ReadingTeamId = request.Terms.ReadingTeamId,
                NextReadingAt = due,
                AskAt = due,
                CreatedBy = active.UserId,
                CreatedAt = now,
                ChangedBy = active.UserId,
            };
            context.Add(meter);
            events.Audit("meter.created", MeterSettlement.Subject, meter.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{meter.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(active.UserId, scope, meter, token);
        }, cancellationToken);
    }

    public Task<MeterDetails> ChangeAsync(
        ActiveSession active, Guid id, MeterChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        RejectedException.ThrowIfAny(change.Terms.Check(clock.GetUtcNow()));
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, change.Version, key, location, async (meter, scope, token) =>
            {
                // A meter of an asset out of use can still be taken out of use.
                if (change.IsActive)
                {
                    await RequireReadersAsync(change.Terms, await RequireAssetAsync(scope, meter.AssetId, token), token);
                    meter.ReadingWorkTypeId = change.Terms.ReadingWorkTypeId;
                    meter.ReadingTeamId = change.Terms.ReadingTeamId;
                }

                meter.Name = change.Terms.Name.Trim();
                meter.IntervalDays = change.Terms.IntervalDays;
                meter.ReadingTitle = change.Terms.ReadingTitle.Trim();
                meter.NextReadingAt = change.Terms.NextReadingAt.ToUniversalTime();
                meter.IsActive = change.IsActive;
                meter.ChangedBy = active.UserId;
                meter.AskAt = change.IsActive ? meter.NextReadingAt : null;
                events.Audit("meter.changed", MeterSettlement.Subject, id, active.UserId);
            }, cancellationToken);
    }

    public Task<MeterDetails> AddRuleAsync(
        ActiveSession active, Guid id, NewMeterRule request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        RejectedException.ThrowIfAny(request.Terms.Check(request.Condition, isNew: true));
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, version: null, key, location, async (meter, scope, token) =>
            {
                RequireInUse(meter);
                if (request.Condition is MeterCondition.EveryUse && meter.Kind is not MeterKind.Counter)
                {
                    throw CounterOnly();
                }

                await RequireTargetsAsync(request.Terms, await RequireAssetAsync(scope, meter.AssetId, token), token);
                await RequireStartAsync(meter, request.Terms.StartValue, token);
                var now = clock.GetUtcNow();
                var rule = new MeterRule
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = meter.TenantId,
                    MeterId = id,
                    Condition = request.Condition,
                    Threshold = request.Terms.Threshold,
                    StartValue = request.Terms.StartValue,
                    StartEpoch = meter.Epoch,
                    StartSetAt = now,
                    Title = request.Terms.Title,
                    Description = request.Terms.Description,
                    WorkTypeId = request.Terms.WorkTypeId,
                    Priority = request.Terms.Priority,
                    TeamId = request.Terms.TeamId,
                    CreatedBy = active.UserId,
                    CreatedAt = now,
                    ChangedBy = active.UserId,
                };
                request.Terms.WriteTo(rule);
                request.Terms.WriteTargetsTo(rule);
                context.Add(rule);
                events.Audit("meter.rule_added", MeterSettlement.Subject, id, active.UserId, new { ruleId = rule.Id });
            }, cancellationToken);
    }

    public Task<MeterDetails> ChangeRuleAsync(
        ActiveSession active, Guid id, Guid ruleId, MeterRuleChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return writer.ChangeAsync(
            active, Permission.ManageWorkOrders, id, version: null, key, location, async (meter, scope, token) =>
            {
                var rule = await context.MeterRules.SingleOrDefaultAsync(
                    row => row.Id == ruleId && row.MeterId == id, token)
                    ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
                if (rule.Version != change.Version)
                {
                    throw new RejectedException(RejectionKind.Conflict, "version.conflict");
                }

                RejectedException.ThrowIfAny(change.Terms.Check(rule.Condition, isNew: false));
                if (change.IsActive)
                {
                    RequireInUse(meter);
                    await RequireTargetsAsync(change.Terms, await RequireAssetAsync(scope, meter.AssetId, token), token);
                    change.Terms.WriteTargetsTo(rule);
                    if (!rule.IsActive)
                    {
                        await settlement.EndFinishedAsync(rule, token);
                    }
                }

                if (change.Terms.StartValue is { } start)
                {
                    await RequireStartAsync(meter, start, token);
                    (rule.StartValue, rule.StartEpoch, rule.StartSetAt) = (start, meter.Epoch, clock.GetUtcNow());
                }

                change.Terms.WriteTo(rule);
                rule.IsActive = change.IsActive;
                rule.ChangedBy = active.UserId;
                rule.Version++;
                events.Audit("meter.rule_changed", MeterSettlement.Subject, id, active.UserId, new { ruleId });
            }, cancellationToken);
    }

    internal static RejectedException CounterOnly() => new(RejectionKind.Mismatch, "meter.counter_only");

    internal static void RequireInUse(Meter meter)
    {
        if (!meter.IsActive)
        {
            throw OutOfUse();
        }
    }

    internal static RejectedException OutOfUse() => new(RejectionKind.Conflict, "meter.out_of_use");

    /// <summary>A start above the present value would put the next maintenance off without anybody noticing.</summary>
    private async Task RequireStartAsync(Meter meter, decimal? start, CancellationToken cancellationToken)
    {
        if (start is not null && await context.FindPresentAsync(meter, cancellationToken) is { } present
            && start > present.Value)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["startValue"] = ["meter.start_range"] });
        }
    }

    /// <summary>A sample is refused, because the work of its meter would be real (ADR-0039).</summary>
    /// <returns>The site of the asset.</returns>
    private async Task<Guid> RequireAssetAsync(AccessScope scope, Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await assets.Within(scope).Where(row => row.Id == assetId && row.IsActive)
            .Select(row => new { row.FacilityId, IsSample = row.SampleSetId != null })
            .SingleOrDefaultAsync(cancellationToken) ?? throw WorkOrderRefusals.WrongTarget("assetId");
        return asset.IsSample ? throw WorkOrderRefusals.SampleNotAllowed() : asset.FacilityId;
    }

    private async Task RequireReadersAsync(MeterTerms terms, Guid facilityId, CancellationToken cancellationToken)
    {
        if (!await context.WorkTypes.AnyAsync(
            row => row.Id == terms.ReadingWorkTypeId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("readingWorkTypeId");
        }

        if (!await context.Teams.AnyAsync(
            row => row.Id == terms.ReadingTeamId && row.FacilityId == facilityId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("readingTeamId");
        }
    }

    /// <summary>Everybody who sees the asset sees the rule, so it never carries a sensitive category.</summary>
    private async Task RequireTargetsAsync(MeterRuleTerms terms, Guid facilityId, CancellationToken cancellationToken)
    {
        if (terms.CategoryId is { } categoryId && !await context.RequestCategories.AnyAsync(
            row => row.Id == categoryId && row.IsActive && !row.IsSensitive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("categoryId");
        }

        if (!await context.WorkTypes.AnyAsync(row => row.Id == terms.WorkTypeId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("workTypeId");
        }

        await assignments.RequireAsync(
            new Assignment(null, terms.TeamId, null), facilityId, new WorkKind(terms.WorkTypeId, terms.CategoryId),
            cancellationToken);
    }
}
