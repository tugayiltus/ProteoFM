using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>Says who makes a last control.</summary>
public sealed class LastControlService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    LastControlReader reader, AssignmentRules assignments, TimeProvider clock)
{
    /// <summary>
    /// Gives the control to a technician who had no part in the work. It becomes an inspection that stands alone, and that
    /// person starts it. After that inspection was cancelled, somebody else can get the control.
    /// </summary>
    public Task<LastControlItem> AssignAsync(
        ActiveSession active, Guid id, LastControlAssignment assignment, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(assignment);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageWorkOrders, token);
            var workId = await reader.Within(scope, active.UserId).Where(row => row.Id == id)
                .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(token) ?? throw ControlRefusals.NotFound();

            // The work first, as everywhere. While it is held it cannot go back.
            await context.LockWorkOrderAsync(workId, token);
            await context.LockLastControlAsync(id, token);
            var row = await context.LastControls.SingleAsync(control => control.Id == id, token);
            var work = await context.WorkOrders.AsNoTracking().SingleAsync(entry => entry.Id == workId, token);
            if (row.Version != assignment.Version)
            {
                throw ControlRefusals.Outdated();
            }

            if (row.CancelledAt is not null || await context.Inspections.AnyAsync(
                form => form.LastControlId == id && form.Status != InspectionStatus.Cancelled, token))
            {
                throw ControlRefusals.AlreadyAssigned();
            }

            if (!await assignments.TechniciansFor(work).AnyAsync(member => member.Id == assignment.AssigneeId, token))
            {
                throw ControlRefusals.WrongTarget("assigneeId");
            }

            if (await HadAPartAsync(work, assignment.AssigneeId, token))
            {
                throw ControlRefusals.NotIndependent();
            }

            // The asset can have moved since. The inspection then keeps only the place.
            var assetId = await context.Assets
                .Where(asset => asset.Id == work.AssetId && asset.FacilityId == work.FacilityId)
                .Select(asset => (Guid?)asset.Id).SingleOrDefaultAsync(token);
            var form = new Inspection
            {
                Id = Guid.CreateVersion7(),
                TenantId = row.TenantId,
                FacilityId = row.FacilityId,
                ProcedureVersionId = row.ProcedureVersionId,
                LastControlId = id,
                LocationId = work.LocationId,
                AssetId = assetId,
                AssigneeId = assignment.AssigneeId,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(form);
            row.Version++;
            events.Audit("inspection.created", Inspection.Subject, form.Id, active.UserId, new { lastControlId = id });
            events.Audit("last_control.assigned", LastControl.Subject, id, active.UserId, new { inspectionId = form.Id });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("control.already_assigned", token);
            return (await reader.DescribeAsync([row], scope, active.UserId, token)).Single();
        }, cancellationToken);
    }

    /// <summary>Whether the person has the work, delivered it or recorded time on it.</summary>
    private Task<bool> HadAPartAsync(WorkOrder work, Guid memberId, CancellationToken cancellationToken) =>
        context.Memberships.AnyAsync(
            member => member.Id == memberId && (member.Id == work.AssigneeId || member.UserId == work.SubmittedBy
                || context.TimeEntries.Any(entry => entry.WorkOrderId == work.Id && entry.UserId == member.UserId)),
            cancellationToken);
}
