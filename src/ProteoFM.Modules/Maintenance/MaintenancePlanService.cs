using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Maintenance;

/// <param name="AssetId">The plan stays with this asset.</param>
/// <param name="Terms">What the plan says.</param>
public sealed record NewMaintenancePlan(
    [property: JsonRequired] Guid AssetId, [property: JsonRequired] MaintenanceTerms Terms);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Reason">Why the plan changes. Required when its periods change.</param>
/// <param name="Terms">What the plan says from the next publication on.</param>
public sealed record MaintenancePlanChange(
    [property: JsonRequired] int Version, string? Reason, [property: JsonRequired] MaintenanceTerms Terms);

/// <param name="Version">The version that the person saw.</param>
public sealed record MaintenancePlanStep([property: JsonRequired] int Version);

/// <param name="Version">The version that the person saw.</param>
/// <param name="Reason">Why there is no new work.</param>
public sealed record MaintenancePlanSuspension([property: JsonRequired] int Version, string Reason);

internal sealed record IntervalChange(RecurrenceUnit Unit, int Every, string Reason);

/// <summary>Keeps the maintenance plans. The worker makes their work.</summary>
public sealed class MaintenancePlanService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, AssignmentRules assignments,
    MaintenanceSettlement settlement, MaintenanceConflicts conflicts, MaintenanceReader reader,
    MaintenanceNames names, LocationReader locations, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const int PreviewPeriods = 12;

    /// <summary>Shows what a plan would do. It keeps nothing.</summary>
    public Task<MaintenancePreview> PreviewAsync(
        ActiveSession active, NewMaintenancePlan request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        request.Terms.Validate(now);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await RequireTargetsAsync(request.Terms, await RequireAssetAsync(scope, request.AssetId, token), token);
            var asset = await assets.FindAsync(scope, request.AssetId, token);
            var facility = await context.Facilities.AsNoTracking().SingleAsync(row => row.Id == asset.FacilityId, token);
            var path = asset.LocationId is { } place ? (await locations.PathAsync([place], token))[place] : [];
            var plan = new MaintenancePlan
            {
                Id = Guid.CreateVersion7(),
                TenantId = asset.TenantId,
                AssetId = asset.Id,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            var revision = Draft(plan, 1, request.Terms, active.UserId, now);
            var maintainer = (await names.ReadAsync([revision], token)).MaintainerOf(revision);
            return new MaintenancePreview(
                new AssetReference(asset.Id, asset.Code, asset.Name, asset.SampleSetId != null),
                new NamedReference(facility.Id, facility.Name),
                [.. path.Select(step => step.Name)], revision.TimeZone, revision.EstimateMinutes, maintainer,
                [
                    .. revision.ToSchedule().After(null).SkipWhile(period => period.At <= now).Take(PreviewPeriods)
                        .Select(period => new MaintenancePreviewPeriod(
                            period.On, period.At, period.At.AddMinutes(revision.EstimateMinutes),
                            period.At.AddDays(-revision.WarningDays))),
                ]);
        }, cancellationToken);
    }

    /// <summary>What stops the publication of the draft, or the plan as it is when it has none.</summary>
    public Task<IReadOnlyList<MaintenanceConflict>> ReadConflictsAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var plan = await reader.FindAsync(scope, id, token);
            var revision = await context.MaintenancePlanRevisions.AsNoTracking().Where(row => row.PlanId == id)
                .OrderByDescending(row => row.Number).FirstAsync(token);
            var rows = await context.OpenOccurrences().AsNoTracking().Where(row => row.PlanId == id).ToListAsync(token);
            var periods = new MaintenancePeriods(plan, rows);
            periods.PassOver(clock.GetUtcNow(), revision.ToSchedule());
            periods.Follow(revision, revision.ToSchedule());
            var found = await conflicts.FindAsync(plan, revision, periods, active.UserId, isShown: true, token);
            var others = found.Select(row => row.PlanId).OfType<Guid>().Distinct().ToList();
            var seen = await reader.Within(scope).Where(row => others.Contains(row.Id)).Select(row => row.Id)
                .ToListAsync(token);
            return (IReadOnlyList<MaintenanceConflict>)
            [
                .. found.Select(row => row.PlanId is { } other && seen.Contains(other)
                    ? row : row with { PlanId = null, Title = null }),
            ];
        }, cancellationToken);

    public Task<MaintenancePlanDetails> CreateAsync(
        ActiveSession active, NewMaintenancePlan request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        request.Terms.Validate(now);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);

            // A category that becomes sensitive at the same moment waits, or is seen here.
            scope = await access.LockAsync(active, Permission.ManageWorkOrders, token);
            var facilityId = await RequireAssetAsync(scope, request.AssetId, token);
            await RequireTargetsAsync(request.Terms, facilityId, token);
            var plan = new MaintenancePlan
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = request.AssetId,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            context.Add(plan);
            context.Add(Draft(plan, 1, request.Terms, active.UserId, now));
            events.Audit("maintenance_plan.created", MaintenanceSettlement.Subject, plan.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{plan.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(plan, token);
        }, cancellationToken);
    }

    /// <summary>Changes the draft, or starts one from the published revision. What is published goes on until then.</summary>
    public Task<MaintenancePlanDetails> ChangeAsync(
        ActiveSession active, Guid id, MaintenancePlanChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var now = clock.GetUtcNow();
        change.Terms.Validate(now);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("reason", change.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, id, change.Version, key, location, async (plan, scope, token) =>
        {
            var latest = await context.MaintenancePlanRevisions.Where(row => row.PlanId == id)
                .OrderByDescending(row => row.Number).FirstAsync(token);
            var reason = string.IsNullOrWhiteSpace(change.Reason) ? null : change.Reason.Trim();
            if (reason is null && !change.Terms.HasDatesOf(latest))
            {
                RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["reason"] = ["required"] });
            }

            await RequireTargetsAsync(change.Terms, await RequireAssetAsync(scope, plan.AssetId, token), token, id);
            if (latest.PublishedAt is null)
            {
                change.Terms.WriteTo(latest);
                latest.Reason = reason ?? latest.Reason;
            }
            else
            {
                var draft = Draft(plan, latest.Number + 1, change.Terms, active.UserId, now);
                draft.Reason = reason;
                context.Add(draft);
            }

            events.Audit("maintenance_plan.changed", MaintenanceSettlement.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>
    /// Makes the draft count from now on. It is refused when another plan needs the same asset, person or team at the same
    /// time. A suspended plan stays suspended.
    /// </summary>
    public Task<MaintenancePlanDetails> PublishAsync(
        ActiveSession active, Guid id, MaintenancePlanStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(step);
        return WriteAsync(active, id, step.Version, key, location, async (plan, scope, token) =>
        {
            var draft = await context.MaintenancePlanRevisions
                .SingleOrDefaultAsync(row => row.PlanId == id && row.PublishedAt == null, token) ?? throw WrongState();
            await PublishAsync(plan, draft, scope, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Stops new work. Work that is made stays open.</summary>
    public Task<MaintenancePlanDetails> SuspendAsync(
        ActiveSession active, Guid id, MaintenancePlanSuspension suspension, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(suspension);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", suspension.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, id, suspension.Version, key, location, async (plan, _, token) =>
        {
            if (plan.SuspendedAt is not null || await settlement.FindCurrentAsync(id, token) is null)
            {
                throw WrongState();
            }

            plan.Suspend(clock.GetUtcNow(), active.UserId, suspension.Reason.Trim());
            events.Audit("maintenance_plan.suspended", MaintenanceSettlement.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Goes on with the next period. Those that passed in between are recorded, and get no work.</summary>
    public Task<MaintenancePlanDetails> ResumeAsync(
        ActiveSession active, Guid id, MaintenancePlanStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(step);
        return WriteAsync(active, id, step.Version, key, location, async (plan, scope, token) =>
        {
            if (plan.SuspendedAt is null || await settlement.FindCurrentAsync(id, token) is not { } current)
            {
                throw WrongState();
            }

            await RequireAssetAsync(scope, plan.AssetId, token);
            if (await context.IsSensitiveAsync(current.CategoryId, token))
            {
                throw WorkOrderRefusals.WrongTarget("categoryId");
            }

            var periods = await context.ReadPeriodsAsync(plan, token);
            settlement.Close(plan, current, periods, clock.GetUtcNow());
            MaintenanceConflicts.Refuse(
                await conflicts.FindAsync(plan, current, periods, active.UserId, isShown: false, token));
            plan.Resume();
            MaintenanceSettlement.Await(plan, current, periods);
            events.Audit("maintenance_plan.resumed", MaintenanceSettlement.Subject, id, active.UserId);
        }, cancellationToken);
    }

    internal static RejectedException WrongState() => new(RejectionKind.Conflict, "maintenance.wrong_state");

    /// <summary>
    /// Changes only the interval of a plan, as a new published revision. A person decided it, and the reason stays in the
    /// history of the plan.
    /// </summary>
    /// <param name="decide">Records the decision. It runs after the version of the plan was checked.</param>
    internal Task<MaintenancePlanDetails> ChangeIntervalAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<CancellationToken, Task<IntervalChange>> decide, CancellationToken cancellationToken) =>
        WriteAsync(active, id, version, key, location, async (plan, scope, token) =>
        {
            var change = await decide(token);
            var latest = await context.MaintenancePlanRevisions.Where(row => row.PlanId == id)
                .OrderByDescending(row => row.Number).FirstAsync(token);
            if (latest.PublishedAt is null)
            {
                // Somebody prepares other terms. They must not be published by the way.
                throw WrongState();
            }

            var now = clock.GetUtcNow();
            var terms = MaintenanceTerms.Of(latest) with { Unit = change.Unit, Every = change.Every };
            terms.Validate(now);
            var draft = Draft(plan, latest.Number + 1, terms, active.UserId, now);
            draft.Reason = change.Reason;
            context.Add(draft);
            await context.SaveChangesAsync(token);
            events.Audit("maintenance_plan.changed", MaintenanceSettlement.Subject, id, active.UserId);
            await PublishAsync(plan, draft, scope, active.UserId, token);
        }, cancellationToken);

    /// <summary>Runs a change of one plan. Holds the organization, because a plan can meet every other one.</summary>
    internal Task<MaintenancePlanDetails> WriteAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string location,
        Func<MaintenancePlan, AccessScope, CancellationToken, Task> change, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageWorkOrders, token);
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM org.maintenance_plans WHERE id = {id} FOR UPDATE", token);
            var plan = await reader.Within(scope).AsTracking().SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (plan.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(plan, scope, token);
            plan.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(plan, token);
        }, cancellationToken);

    private async Task PublishAsync(
        MaintenancePlan plan, MaintenancePlanRevision draft, AccessScope scope, Guid userId,
        CancellationToken cancellationToken)
    {
        await RequireTargetsAsync(
            MaintenanceTerms.Of(draft), await RequireAssetAsync(scope, plan.AssetId, cancellationToken),
            cancellationToken, plan.Id);
        var now = clock.GetUtcNow();
        var periods = await context.ReadPeriodsAsync(plan, cancellationToken);
        if (await settlement.FindCurrentAsync(plan.Id, cancellationToken) is { } current)
        {
            await FinishAsync(plan, current, periods, now, cancellationToken);
        }

        var schedule = draft.ToSchedule();
        periods.PassOver(now, schedule);
        periods.Follow(draft, schedule);
        if (periods.NextTarget(schedule) is null)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["endsOn"] = ["maintenance.no_period"] });
        }

        if (periods.Moved.Any(row => schedule.DayOf(row.DueAt) > schedule.EndsOn))
        {
            RejectedException.ThrowIfAny(
                new Dictionary<string, string[]> { ["endsOn"] = ["maintenance.moved_after_end"] });
        }

        (draft.PublishedAt, draft.PublishedBy) = (now, userId);
        if (plan.SuspendedAt is null)
        {
            MaintenanceConflicts.Refuse(
                await conflicts.FindAsync(plan, draft, periods, userId, isShown: false, cancellationToken));
            MaintenanceSettlement.Await(plan, draft, periods);
        }

        events.Audit(
            "maintenance_plan.published", MaintenanceSettlement.Subject, plan.Id, userId,
            new { number = draft.Number });
    }

    private static MaintenancePlanRevision Draft(
        MaintenancePlan plan, int number, MaintenanceTerms terms, Guid userId, DateTimeOffset now)
    {
        var draft = new MaintenancePlanRevision
        {
            Id = Guid.CreateVersion7(),
            TenantId = plan.TenantId,
            PlanId = plan.Id,
            Number = number,
            Title = terms.Title,
            Description = terms.Description,
            WorkTypeId = terms.WorkTypeId,
            CategoryId = terms.CategoryId,
            Priority = terms.Priority,
            EstimateMinutes = terms.EstimateMinutes,
            Unit = terms.Unit,
            Every = terms.Every,
            StartsOn = terms.StartsOn,
            LocalMinute = terms.LocalMinute,
            TimeZone = terms.TimeZone,
            Months = [],
            SkippedDays = [],
            WarningDays = terms.WarningDays,
            CreatedBy = userId,
            CreatedAt = now,
        };
        terms.WriteTo(draft);
        return draft;
    }

    /// <summary>Brings the periods of the revision that counted until now to an end.</summary>
    private Task FinishAsync(
        MaintenancePlan plan, MaintenancePlanRevision current, MaintenancePeriods periods, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (plan.SuspendedAt is null)
        {
            return settlement.SettleAsync(plan, current, periods, now, cancellationToken);
        }

        settlement.Close(plan, current, periods, now);
        return Task.CompletedTask;
    }

    /// <summary>A sample is refused: the work of its plan would be real, tell people and keep the sample (ADR-0039).</summary>
    /// <returns>The site of the asset.</returns>
    private async Task<Guid> RequireAssetAsync(AccessScope scope, Guid assetId, CancellationToken cancellationToken)
    {
        var asset = await assets.Within(scope).Where(row => row.Id == assetId && row.IsActive)
            .Select(row => new { row.FacilityId, IsSample = row.SampleSetId != null })
            .SingleOrDefaultAsync(cancellationToken) ?? throw WorkOrderRefusals.WrongTarget("assetId");
        return asset.IsSample ? throw WorkOrderRefusals.SampleNotAllowed() : asset.FacilityId;
    }

    /// <param name="planId">The plan that changes. Null for a new one and for a preview.</param>
    private async Task RequireTargetsAsync(
        MaintenanceTerms terms, Guid facilityId, CancellationToken cancellationToken, Guid? planId = null)
    {
        // Everybody with the maintenance rights reads a plan, so it never carries a sensitive category.
        if (!await context.RequestCategories.AnyAsync(
            row => row.Id == terms.CategoryId && row.IsActive && !row.IsSensitive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("categoryId");
        }

        if (!await context.WorkTypes.AnyAsync(row => row.Id == terms.WorkTypeId && row.IsActive, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("workTypeId");
        }

        if (terms.ProcedureId is { } procedureId)
        {
            await RequireProcedureAsync(procedureId, planId, cancellationToken);
        }

        await assignments.RequireAsync(
            terms.Maintainer, facilityId, new(terms.WorkTypeId, terms.CategoryId), cancellationToken);
    }

    /// <summary>
    /// An archived procedure cannot be chosen. A plan that is published with it may keep it, because its work goes on with it
    /// anyway and the planner must be able to change something else.
    /// </summary>
    private async Task RequireProcedureAsync(Guid procedureId, Guid? planId, CancellationToken cancellationToken)
    {
        // Otherwise somebody could archive it between this check and the end of the transaction.
        await context.KeepProcedureAsync(procedureId, cancellationToken);
        var isUsable = await context.Procedures.AnyAsync(
            row => row.Id == procedureId
                && (row.IsActive
                    || context.CurrentRevisions().Any(now => now.PlanId == planId && now.ProcedureId == procedureId))
                && context.PublishedProcedures.Any(version => version.ProcedureId == row.Id), cancellationToken);
        if (!isUsable)
        {
            throw WorkOrderRefusals.WrongTarget("procedureId");
        }
    }
}
