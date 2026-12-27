using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.WorkPermits;

/// <summary>A permit that the work needs.</summary>
/// <param name="Gap">Why the work cannot go on. Null when there is a valid permit.</param>
internal sealed record PermitNeed(Guid TypeId, PermitGap? Gap);

/// <summary>
/// The only place that decides whether dangerous work may begin or go on. Every start of work, of a timer, of a visit and of
/// a step asks here. Samples pass, because nobody does them.
/// </summary>
public sealed class PermitGate(
    ProteoDbContext context, WorkTimer timer, SlaClock slaClock, EventRecorder events, Notifier notifier,
    TimeProvider clock)
{
    /// <param name="work">The work that is about to begin or to go on.</param>
    /// <param name="userId">Who works. Null for the assigned person, when somebody else takes the step.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal async Task RequireAsync(WorkOrder work, Guid? userId, CancellationToken cancellationToken)
    {
        var worker = await WorkerOfAsync(work, userId, cancellationToken);
        if (await HasLiftedAsync(work, worker, cancellationToken))
        {
            throw PermitRefusals.LiftedByWorker();
        }

        if ((await NeedsOfAsync(work, worker, cancellationToken)).Any(need => need.Gap is not null))
        {
            throw PermitRefusals.Needed();
        }
    }

    /// <summary>Refuses a step of an inspection. One that belongs to no work needs no permit.</summary>
    internal async Task RequireStepAsync(Guid? workOrderId, Guid userId, CancellationToken cancellationToken)
    {
        if (workOrderId is { } id)
        {
            await RequireAsync(
                await context.WorkOrders.SingleAsync(row => row.Id == id, cancellationToken), userId, cancellationToken);
        }
    }

    /// <summary>
    /// Refuses the begin of a job of a vendor whose work needs a permit. Nobody from outside is in the crew of a permit, so
    /// also a started one does not cover them. The database answers only yes or no, because it hides every permit from vendors.
    /// </summary>
    internal async Task RequireForVendorAsync(Guid workOrderId, CancellationToken cancellationToken)
    {
        if (await NeedsPermitAsync(workOrderId, cancellationToken))
        {
            throw PermitRefusals.NotForVendor();
        }
    }

    internal Task<bool> NeedsPermitAsync(Guid workOrderId, CancellationToken cancellationToken) =>
        context.Database.SqlQuery<bool>($"""SELECT org.needs_work_permit({workOrderId}) AS "Value" """)
            .SingleAsync(cancellationToken);

    internal async Task<bool> HasGapAsync(WorkOrder work, Guid? userId, CancellationToken cancellationToken)
    {
        var worker = await WorkerOfAsync(work, userId, cancellationToken);
        return await HasLiftedAsync(work, worker, cancellationToken)
            || (await NeedsOfAsync(work, worker, cancellationToken)).Any(need => need.Gap is not null);
    }

    private async Task<Guid?> WorkerOfAsync(WorkOrder work, Guid? userId, CancellationToken cancellationToken) =>
        userId is null
            ? work.AssigneeId
            : await context.Memberships.Where(member => member.UserId == userId).Select(member => (Guid?)member.Id)
                .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Whoever took a need away never does the work, also when they get it later.</summary>
    private Task<bool> HasLiftedAsync(WorkOrder work, Guid? membershipId, CancellationToken cancellationToken) =>
        context.WorkPermitRequirements.AnyAsync(row => row.WorkOrderId == work.Id && row.LiftedBy != null
            && context.Memberships.Any(member => member.Id == membershipId && member.UserId == row.LiftedBy),
            cancellationToken);

    /// <summary>
    /// Keeps the needs that a new kind or a new category of the work would take away. They hang on the work itself from now on,
    /// until somebody without a part in it lifts them. Every change of these two fields asks here before it writes them.
    /// </summary>
    internal async Task KeepNeedsAsync(
        WorkOrder work, Guid workTypeId, Guid? categoryId, Guid userId, CancellationToken cancellationToken)
    {
        if (work.SampleSetId is not null || (work.WorkTypeId == workTypeId && work.CategoryId == categoryId))
        {
            return;
        }

        var needed = await context.PermitRequirementsOf(work).Select(row => row.PermitTypeId).Distinct()
            .ToListAsync(cancellationToken);
        var after = await context.WorkPermitRequirements
            .Where(row => row.LiftedAt == null && (row.WorkTypeId == workTypeId
                || (row.CategoryId != null && row.CategoryId == categoryId) || row.WorkOrderId == work.Id))
            .Select(row => row.PermitTypeId).ToListAsync(cancellationToken);
        var kept = needed.Except(after).ToList();
        if (kept.Count == 0)
        {
            return;
        }

        context.AddRange(kept.Select(typeId => OwnNeed(work, typeId, userId)));
        events.Audit("work_order.permits_kept", WorkOrder.Subject, work.Id, userId, new { PermitTypeIds = kept });
    }

    /// <summary>A need of this one work order.</summary>
    internal WorkPermitRequirement OwnNeed(WorkOrder work, Guid typeId, Guid userId) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = work.TenantId,
        PermitTypeId = typeId,
        WorkOrderId = work.Id,
        CreatedBy = userId,
        CreatedAt = clock.GetUtcNow(),
    };

    /// <summary>What the work needs and what is missing for this person.</summary>
    internal async Task<IReadOnlyList<PermitNeed>> NeedsOfAsync(
        WorkOrder work, Guid? membershipId, CancellationToken cancellationToken)
    {
        if (work.SampleSetId is not null)
        {
            return [];
        }

        var typeIds = await context.PermitRequirementsOf(work).Select(row => row.PermitTypeId).Distinct()
            .OrderBy(id => id).ToListAsync(cancellationToken);
        if (typeIds.Count == 0)
        {
            return [];
        }

        var permits = await context.WorkPermits.AsNoTracking()
            .Where(row => row.WorkOrderId == work.Id && typeIds.Contains(row.PermitTypeId))
            .ToListAsync(cancellationToken);
        List<PermitNeed> needs = [];
        foreach (var typeId in typeIds)
        {
            var own = permits.FindAll(row => row.PermitTypeId == typeId);
            needs.Add(new(typeId, own.Find(row => row.State == WorkPermitState.Active) is { } active
                ? await GapOfAsync(active, work, membershipId, cancellationToken)
                : own.Exists(row => row.State is WorkPermitState.Draft or WorkPermitState.Submitted
                    or WorkPermitState.Reviewed or WorkPermitState.Approved)
                    ? PermitGap.NotStarted
                    : PermitGap.Missing));
        }

        return needs;
    }

    /// <summary>
    /// Follows a change of the place, the asset, the kind or the category. A permit that was given for the work as it was
    /// ends, and the work rests when it is not covered any more. The caller stores the work.
    /// </summary>
    internal async Task FollowAsync(WorkOrder work, Guid userId, CancellationToken cancellationToken)
    {
        var given = await context.WorkPermits.Where(row => row.WorkOrderId == work.Id
            && (row.State == WorkPermitState.Approved || row.State == WorkPermitState.Active)).ToListAsync(cancellationToken);
        foreach (var permit in given.Where(permit => !PermitRules.Fits(permit, work)))
        {
            permit.State = WorkPermitState.Suspended;
            permit.StoppedAt = clock.GetUtcNow();
            permit.StopReason = PermitStop.ScopeChanged;
            permit.Version++;
            events.Audit("work_permit.scope_changed", WorkPermit.Subject, permit.Id, userId);
            await TellEndAsync(permit, work, userId, cancellationToken);
        }

        // The check reads the permits from the database.
        await context.SaveOrRejectAsync("version.conflict", cancellationToken);
        await HoldUncoveredAsync(work, clock.GetUtcNow(), userId, cancellationToken);
    }

    /// <summary>Lets running work rest and stops its timer when a permit is missing now. The caller stores the work.</summary>
    /// <param name="work">The locked work.</param>
    /// <param name="endedAt">When the work lost its permit. The timer counts no minute after it.</param>
    /// <param name="userId">Who caused it, or null for the end of the period.</param>
    /// <param name="cancellationToken">Ends the check.</param>
    /// <returns>True when the work rests because of it.</returns>
    internal async Task<bool> HoldUncoveredAsync(
        WorkOrder work, DateTimeOffset endedAt, Guid? userId, CancellationToken cancellationToken)
    {
        if (work.Status != WorkOrderStatus.InProgress || !await HasGapAsync(work, null, cancellationToken))
        {
            return false;
        }

        work.Status = WorkOrderStatus.OnHold;
        work.HoldReason = HoldReason.Approval;
        work.HoldNote = null;
        await timer.StopAsync(work.Id, endedAt, cancellationToken);
        events.Audit("work_order.permit_stopped", WorkOrder.Subject, work.Id, userId);
        return true;
    }

    /// <summary>The same for a change that did not begin with the work, so its clock and its version follow here.</summary>
    internal async Task HoldAndCountAsync(
        WorkOrder work, DateTimeOffset endedAt, Guid? userId, CancellationToken cancellationToken)
    {
        if (await HoldUncoveredAsync(work, endedAt, userId, cancellationToken))
        {
            await slaClock.FollowAsync(work, cancellationToken);
            work.Version++;
        }
    }

    /// <summary>Tells the applicant and the assigned person that the permit counts no more.</summary>
    internal async Task TellEndAsync(WorkPermit permit, WorkOrder work, Guid? userId, CancellationToken cancellationToken)
    {
        var users = await notifier.AssigneeOfAsync(work, cancellationToken);
        notifier.Notify(work, $"work_permit_ended:{permit.Id}", userId, users.Append(permit.ApplicantId)
            .Distinct().Select(user => new NotificationTarget(user, NotificationKind.WorkPermitEnded)));
    }

    /// <summary>Work is not delivered or cancelled while its crew still answers for the place.</summary>
    internal async Task RequireHandedBackAsync(Guid workOrderId, CancellationToken cancellationToken)
    {
        if (await context.WorkPermits.AnyAsync(row => row.WorkOrderId == workOrderId && row.StartedAt != null
            && (row.State == WorkPermitState.Active || row.State == WorkPermitState.Suspended
                || row.State == WorkPermitState.Expired), cancellationToken))
        {
            throw PermitRefusals.NotHandedBack();
        }
    }

    /// <summary>What is wrong with a permit, whatever its state. The approval, the start and the work ask the same.</summary>
    /// <param name="permit">The permit.</param>
    /// <param name="work">The work as it is now.</param>
    /// <param name="membershipId">Who works. Null when nobody works yet.</param>
    /// <param name="cancellationToken">Ends the reading.</param>
    internal async Task<PermitGap?> GapOfAsync(
        WorkPermit permit, WorkOrder work, Guid? membershipId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        if (now < permit.ValidFrom || now >= permit.ValidUntil)
        {
            return PermitGap.OutsidePeriod;
        }

        if (await ContentGapOfAsync(permit, work, cancellationToken) is { } gap)
        {
            return gap;
        }

        return membershipId is { } worker && !await context.WorkPermitCrew.AnyAsync(
            row => row.PermitId == permit.Id && row.MembershipId == worker, cancellationToken)
            ? PermitGap.NotInCrew
            : null;
    }

    /// <summary>The part of the check that does not look at the clock and the worker.</summary>
    internal async Task<PermitGap?> ContentGapOfAsync(
        WorkPermit permit, WorkOrder work, CancellationToken cancellationToken)
    {
        if (!PermitRules.Fits(permit, work))
        {
            return PermitGap.ScopeChanged;
        }

        var newest = await context.NewestPermitTermsAsync(permit.PermitTypeId, cancellationToken);
        if (newest is null || newest.Id != permit.TypeVersionId)
        {
            return PermitGap.MeasuresChanged;
        }

        var crew = await context.WorkPermitCrew.Where(row => row.PermitId == permit.Id)
            .Select(row => row.MembershipId).ToListAsync(cancellationToken);
        return (await context.UnqualifiedAsync(crew, PermitTermsJson.Read(newest.Terms).SkillIds, cancellationToken))
            .Count > 0 ? PermitGap.CrewUnqualified : null;
    }
}
