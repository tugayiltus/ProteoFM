using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Keeps the control plans and what their controls found.</summary>
public sealed class ControlPlanService(
    ProteoDbContext context, OrganizationAccess access, ControlAssets assets, ControlPlanReader reader,
    PersonDirectory people, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<ControlPlanItem> CreateAsync(
        ActiveSession active, NewControlPlan request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        request.Terms.Validate();
        return access.ExecuteAsync(active, Permission.ManageAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageAssets, token);
            var facilityId = await assets.RequireAsync(scope, request.AssetId, token);
            var zone = await context.FindZoneAsync(facilityId, token);
            request.Terms.RequireNearDueDay(zone.DayOf(now));
            await RequireInspectorAsync(request.Terms.InspectorId, facilityId, token);
            var plan = new ControlPlan
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = request.AssetId,
                Title = request.Terms.Title,
                Type = request.Terms.Type,
                Unit = request.Terms.Unit,
                Every = request.Terms.Every,
                NextDueOn = request.Terms.NextDueOn,
                ReminderDays = request.Terms.ReminderDays,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            request.Terms.WriteTo(plan);
            plan.ScheduleNotice(zone);
            context.Add(plan);
            events.Audit("control_plan.created", ControlPlan.Subject, plan.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{plan.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(plan, token);
        }, cancellationToken);
    }

    public Task<ControlPlanItem> ChangeAsync(
        ActiveSession active, Guid id, ControlPlanChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        change.Terms.Validate();
        return access.ExecuteAsync(active, Permission.ManageAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageAssets, token);
            var plan = await HoldAsync(scope, id, change.Version, token);
            var facilityId = await FacilityOfAsync(plan, token);
            var zone = await context.FindZoneAsync(facilityId, token);
            change.Terms.RequireNearDueDay(zone.DayOf(clock.GetUtcNow()));
            if (change.Terms.InspectorId != plan.InspectorId)
            {
                await RequireInspectorAsync(change.Terms.InspectorId, facilityId, token);
            }

            var before = (plan.NextDueOn, plan.ReminderDays, plan.IsActive);
            change.Terms.WriteTo(plan);
            plan.IsActive = change.IsActive;

            // A reminder that has gone out does not come again when only another field changes.
            if (before != (plan.NextDueOn, plan.ReminderDays, plan.IsActive))
            {
                plan.ScheduleNotice(zone);
            }

            events.Audit("control_plan.changed", ControlPlan.Subject, id, active.UserId);
            return await SaveAsync(plan, key, location, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Adds what a control found. The inspector enters it, or whoever keeps the plans. A failed control leaves the due day,
    /// so it stays due until another one passes.
    /// </summary>
    public Task<ControlPlanItem> RecordAsync(
        ActiveSession active, Guid id, NewControlRecord record, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(record);
        var now = clock.GetUtcNow();
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", record.Note, Lengths.Description);
        if (!Enum.IsDefined(record.Outcome))
        {
            errors["outcome"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var scope = AccessRules.ScopeOf(grants, Permission.ViewAssets) ?? throw ControlRefusals.Forbidden();
            var plan = await HoldAsync(scope, id, record.Version, token);
            var facilityId = await FacilityOfAsync(plan, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageAssets, facilityId)
                && !await context.MembershipsOf(active.UserId).AnyAsync(member => member == plan.InspectorId, token))
            {
                throw ControlRefusals.Forbidden();
            }

            if (!plan.IsActive)
            {
                throw ControlRefusals.Inactive();
            }

            var zone = await context.FindZoneAsync(facilityId, token);
            if (record.PerformedOn > zone.DayOf(now))
            {
                errors["performedOn"] = ["control.in_the_future"];
                RejectedException.ThrowIfAny(errors);
            }

            context.Add(new ControlRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = plan.TenantId,
                PlanId = plan.Id,
                DueOn = plan.NextDueOn,
                PerformedOn = record.PerformedOn,
                Outcome = record.Outcome,
                InspectorId = plan.InspectorId,
                OutsideBody = plan.OutsideBody,
                Note = ControlPlanTerms.Trimmed(record.Note),
                RecordedBy = active.UserId,
                RecordedAt = now,
            });
            if (record.Outcome == ControlOutcome.Passed && plan.MoveOnFrom(record.PerformedOn))
            {
                plan.ScheduleNotice(zone);
            }

            events.Audit("control_plan.recorded", ControlPlan.Subject, id, active.UserId);
            return await SaveAsync(plan, key, location, token);
        }, cancellationToken);
    }

    private async Task<ControlPlan> HoldAsync(
        AccessScope scope, Guid id, int version, CancellationToken cancellationToken)
    {
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.control_plans WHERE id = {id} FOR UPDATE", cancellationToken);
        await reader.FindAsync(scope, id, cancellationToken);
        var plan = await context.ControlPlans.SingleAsync(row => row.Id == id, cancellationToken);
        return plan.Version == version ? plan : throw ControlRefusals.Outdated();
    }

    private async Task<ControlPlanItem> SaveAsync(
        ControlPlan plan, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        plan.Version++;
        idempotency.Complete(key, location);
        await context.SaveOrRejectAsync("version.conflict", cancellationToken);
        return await reader.DescribeAsync(plan, cancellationToken);
    }

    private Task<Guid> FacilityOfAsync(ControlPlan plan, CancellationToken cancellationToken) =>
        context.Assets.Where(row => row.Id == plan.AssetId).Select(row => row.FacilityId).SingleAsync(cancellationToken);

    private async Task RequireInspectorAsync(Guid? inspectorId, Guid facilityId, CancellationToken cancellationToken)
    {
        if (inspectorId is { } id && !await people.WorkInAsync([id], facilityId, cancellationToken))
        {
            throw ControlRefusals.WrongTarget("inspectorId");
        }
    }
}
