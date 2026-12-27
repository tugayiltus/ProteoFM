using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.WorkPermits;

/// <param name="CrewIds">The memberships of everybody who will work.</param>
/// <param name="ExtraMeasures">What this place needs in addition to the measures of the type.</param>
public sealed record NewWorkPermit(
    [property: JsonRequired] Guid WorkOrderId, [property: JsonRequired] Guid PermitTypeId,
    [property: JsonRequired] DateTimeOffset ValidFrom, [property: JsonRequired] DateTimeOffset ValidUntil,
    string? ExtraMeasures, IReadOnlyList<Guid> CrewIds);

public sealed record WorkPermitChange(
    [property: JsonRequired] int Version, [property: JsonRequired] DateTimeOffset ValidFrom,
    [property: JsonRequired] DateTimeOffset ValidUntil, string? ExtraMeasures, IReadOnlyList<Guid> CrewIds);

/// <param name="Version">The version that the person has read.</param>
public sealed record PermitStep([property: JsonRequired] int Version);

/// <param name="Note">Why the permit is refused or stopped.</param>
public sealed record PermitStepWithReason([property: JsonRequired] int Version, string Note);

/// <param name="FileId">The picture with the signature. The person has added it to the work before.</param>
public sealed record PermitSignature(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid FileId, string? Note);

/// <param name="Confirmed">The numbers of the preconditions that are true at the place, counted from 0. All of them.</param>
public sealed record PermitStart([property: JsonRequired] int Version, IReadOnlyList<int> Confirmed);

public sealed record PermitRenewal(
    [property: JsonRequired] DateTimeOffset ValidFrom, [property: JsonRequired] DateTimeOffset ValidUntil);

/// <summary>The types that this one work order needs, besides those of its kind and its category.</summary>
/// <param name="Reason">Why a type is not needed any more. Required when one falls away.</param>
public sealed record WorkOrderPermitTypes(IReadOnlyList<Guid> PermitTypeIds, string? Reason);

/// <summary>
/// Takes a permit from the request to the end. The approval and the start are two steps with two rights, and nobody decides
/// about a permit of their own.
/// </summary>
public sealed class PermitService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    WorkOrderReader reader, PermitReader permits, PermitGate gate, AssignmentRules assignments, WorkTimer timer,
    SlaClock slaClock, Notifier notifier, TimeProvider clock)
{
    private const int MostPeople = 30;
    private const int MostTypes = 10;

    public Task<WorkPermitDetails> CreateAsync(
        ActiveSession active, NewWorkPermit request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Check(request.ValidFrom, request.ValidUntil, request.ExtraMeasures, request.CrewIds);
        return WriteForWorkAsync(active, request.WorkOrderId, key, async (work, grants, token) =>
        {
            RequireRight(PermitAction.Edit, grants, work);
            WorkOrderRefusals.RefuseSample(work);
            RequireOpen(work);
            var type = await context.WorkPermitTypes.AsNoTracking()
                .SingleOrDefaultAsync(row => row.Id == request.PermitTypeId, token)
                ?? throw WorkOrderRefusals.WrongTarget("permitTypeId");
            var newest = type.IsActive ? await context.NewestPermitTermsAsync(type.Id, token) : null;
            var permit = New(
                active, work, newest ?? throw PermitRefusals.TypeUnpublished(), request.ValidFrom, request.ValidUntil,
                Clean(request.ExtraMeasures), renewedFromId: null);
            context.Add(permit);
            await SetCrewAsync(permit, work, newest, request.CrewIds, token);
            events.Audit("work_permit.created", WorkPermit.Subject, permit.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{permit.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return await permits.DescribeAsync(permit, work, grants, active, token);
        }, cancellationToken);
    }

    /// <summary>Changes a draft. It takes the place of the work and the terms of the type as they are now.</summary>
    public Task<WorkPermitDetails> UpdateAsync(
        ActiveSession active, Guid id, WorkPermitChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        Check(change.ValidFrom, change.ValidUntil, change.ExtraMeasures, change.CrewIds);
        return StepAsync(active, id, change.Version, PermitAction.Edit, key: null, string.Empty, async (step, token) =>
        {
            var newest = await context.NewestPermitTermsAsync(step.Permit.PermitTypeId, token)
                ?? throw PermitRefusals.TypeUnpublished();
            step.Permit.TypeVersionId = newest.Id;
            step.Permit.ScopeLocationId = step.Work.LocationId;
            step.Permit.ScopeAssetId = step.Work.AssetId;
            step.Permit.ScopeWorkTypeId = step.Work.WorkTypeId;
            step.Permit.ScopeCategoryId = step.Work.CategoryId;
            step.Permit.ValidFrom = change.ValidFrom;
            step.Permit.ValidUntil = change.ValidUntil;
            step.Permit.ExtraMeasures = Clean(change.ExtraMeasures);
            await SetCrewAsync(step.Permit, step.Work, newest, change.CrewIds, token);
            events.Audit("work_permit.updated", WorkPermit.Subject, id, active.UserId);
        }, cancellationToken);
    }

    public Task<WorkPermitDetails> SubmitAsync(
        ActiveSession active, Guid id, PermitStep request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StepAsync(active, id, request.Version, PermitAction.Submit, key, location, async (step, token) =>
        {
            await RequireCurrentAsync(step, token);
            step.Permit.State = WorkPermitState.Submitted;
            step.Permit.SubmittedAt = clock.GetUtcNow();
            events.Audit("work_permit.submitted", WorkPermit.Subject, id, active.UserId);
            var approvers = await notifier.HoldersOfAsync(
                step.Work.FacilityId, AccessRules.RolesWith(Permission.ApproveWorkPermits), WorkKind.Of(step.Work), token);
            List<NotificationTarget> targets = [];
            foreach (var approver in approvers.Distinct())
            {
                // Nobody is asked for what they may not decide.
                if (!await context.HasPartAsync(step.Work, approver, token))
                {
                    targets.Add(new(approver, NotificationKind.WorkPermitSubmitted));
                }
            }

            notifier.Notify(step.Work, EventKey(step.Permit), active.UserId, targets);
        }, cancellationToken);
    }

    public Task<WorkPermitDetails> ReviewAsync(
        ActiveSession active, Guid id, PermitStep request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StepAsync(active, id, request.Version, PermitAction.Review, key, location, async (step, token) =>
        {
            await RequireCurrentAsync(step, token);
            step.Permit.State = WorkPermitState.Reviewed;
            step.Permit.ReviewedAt = clock.GetUtcNow();
            step.Permit.ReviewedBy = active.UserId;
            events.Audit("work_permit.reviewed", WorkPermit.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Allows the start. The work itself still may not begin.</summary>
    public Task<WorkPermitDetails> ApproveAsync(
        ActiveSession active, Guid id, PermitSignature request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckNote(request.Note);
        return StepAsync(active, id, request.Version, PermitAction.Approve, key, location, async (step, token) =>
        {
            await RequireCurrentAsync(step, token);
            await RequireSignatureAsync(step, request.FileId, active.UserId, step.Permit.SubmittedAt!.Value, token);
            step.Permit.State = WorkPermitState.Approved;
            step.Permit.ApprovalFileId = request.FileId;
            Decide(step, active, request.Note, "work_permit.approved");
        }, cancellationToken);
    }

    public Task<WorkPermitDetails> RefuseAsync(
        ActiveSession active, Guid id, PermitStepWithReason request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckReason("note", request.Note);
        return StepAsync(active, id, request.Version, PermitAction.Refuse, key, location, (step, _) =>
        {
            step.Permit.State = WorkPermitState.Refused;
            Decide(step, active, request.Note, "work_permit.refused");
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<WorkPermitDetails> WithdrawAsync(
        ActiveSession active, Guid id, PermitStep request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StepAsync(active, id, request.Version, PermitAction.Withdraw, key, location, (step, _) =>
        {
            step.Permit.State = WorkPermitState.Withdrawn;
            events.Audit("work_permit.withdrawn", WorkPermit.Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// Opens the place for the crew after everything that has to be true there was confirmed. The start of a renewal takes
    /// over the place from the permit before it.
    /// </summary>
    public Task<WorkPermitDetails> StartAsync(
        ActiveSession active, Guid id, PermitStart request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StepAsync(active, id, request.Version, PermitAction.Start, key, location, async (step, token) =>
        {
            var now = clock.GetUtcNow();
            if (now < step.Permit.ValidFrom)
            {
                throw PermitRefusals.OutsidePeriod();
            }

            var terms = await RequireCurrentAsync(step, token);
            if (request.Confirmed is null
                || !request.Confirmed.Order().SequenceEqual(Enumerable.Range(0, terms.Preconditions.Count)))
            {
                throw Invalid("confirmed", "work_permit.not_confirmed");
            }

            await TakeOverAsync(step.Permit, active, token);
            if (await context.WorkPermits.AnyAsync(row => row.WorkOrderId == step.Work.Id
                && row.PermitTypeId == step.Permit.PermitTypeId && row.State == WorkPermitState.Active, token))
            {
                throw PermitRefusals.AnotherActive();
            }

            step.Permit.State = WorkPermitState.Active;
            step.Permit.StartedAt = now;
            step.Permit.StartedBy = active.UserId;
            events.Audit("work_permit.started", WorkPermit.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Stops the permit, and with it the work that runs under it. Everybody at the place may do it.</summary>
    public Task<WorkPermitDetails> SuspendAsync(
        ActiveSession active, Guid id, PermitStepWithReason request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckReason("note", request.Note);
        return StepAsync(active, id, request.Version, PermitAction.Suspend, key, location, async (step, token) =>
        {
            var now = clock.GetUtcNow();
            step.Permit.State = WorkPermitState.Suspended;
            step.Permit.StoppedAt = now;
            step.Permit.StoppedBy = active.UserId;
            step.Permit.StopReason = PermitStop.ByPerson;
            step.Permit.StopNote = request.Note.Trim();
            events.Audit("work_permit.suspended", WorkPermit.Subject, id, active.UserId);

            // The check reads the permits from the database.
            await context.SaveOrRejectAsync("version.conflict", token);
            await gate.HoldAndCountAsync(step.Work, now, active.UserId, token);
            await gate.TellEndAsync(step.Permit, step.Work, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Writes a new draft for the same work, type and people. It is reviewed, approved and started like the first one, and
    /// the permit before it stays as it is until then.
    /// </summary>
    public Task<WorkPermitDetails> RenewAsync(
        ActiveSession active, Guid id, PermitRenewal request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return WriteAsync(active, id, key, async (step, token) =>
        {
            RequireStep(PermitAction.Renew, step);
            RequireOpen(step.Work);
            var crew = await context.WorkPermitCrew.Where(row => row.PermitId == id).Select(row => row.MembershipId)
                .ToListAsync(token);
            Check(request.ValidFrom, request.ValidUntil, step.Permit.ExtraMeasures, crew);
            var newest = await context.NewestPermitTermsAsync(step.Permit.PermitTypeId, token)
                ?? throw PermitRefusals.TypeUnpublished();
            var permit = New(
                active, step.Work, newest, request.ValidFrom, request.ValidUntil, step.Permit.ExtraMeasures, id);
            context.Add(permit);

            // Somebody of the crew may have left the facility since. The applicant changes the draft before the request.
            var present = await assignments.TechniciansFor(step.Work).Where(member => crew.Contains(member.Id))
                .Select(member => member.Id).ToListAsync(token);
            await SetCrewAsync(permit, step.Work, newest, present, token);
            events.Audit("work_permit.renewed", WorkPermit.Subject, permit.Id, active.UserId, new { from = id });
            idempotency.Complete(key, $"{collection}/{permit.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return await permits.DescribeAsync(permit, step.Work, step.Grants, active, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Gives the place back in order. The timer stops, and the work can be delivered or needs a new permit. Work that rested
    /// only because of the permit goes on without a timer, because otherwise nobody could deliver it.
    /// </summary>
    public Task<WorkPermitDetails> HandBackAsync(
        ActiveSession active, Guid id, PermitSignature request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        CheckNote(request.Note);
        return StepAsync(active, id, request.Version, PermitAction.HandBack, key, location, async (step, token) =>
        {
            await RequireSignatureAsync(step, request.FileId, active.UserId, step.Permit.StartedAt!.Value, token);
            step.Permit.State = WorkPermitState.HandedBack;
            step.Permit.HandedBackAt = clock.GetUtcNow();
            step.Permit.HandedBackBy = active.UserId;
            step.Permit.HandBackNote = Clean(request.Note);
            step.Permit.HandBackFileId = request.FileId;
            events.Audit("work_permit.handed_back", WorkPermit.Subject, id, active.UserId);
            await timer.StopAsync(step.Work.Id, token);
            if (step.Work is { Status: WorkOrderStatus.OnHold, HoldReason: HoldReason.Approval, AssigneeId: not null })
            {
                step.Work.Status = WorkOrderStatus.InProgress;
                step.Work.HoldReason = null;
                step.Work.HoldNote = null;
                await slaClock.FollowAsync(step.Work, token);
                step.Work.Version++;
            }
        }, cancellationToken);
    }

    /// <summary>Somebody who had no part in the work has seen the place after the hand-back.</summary>
    public Task<WorkPermitDetails> CloseAsync(
        ActiveSession active, Guid id, PermitStep request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return StepAsync(active, id, request.Version, PermitAction.Close, key, location, (step, _) =>
        {
            step.Permit.State = WorkPermitState.Closed;
            step.Permit.ClosedAt = clock.GetUtcNow();
            step.Permit.ClosedBy = active.UserId;
            events.Audit("work_permit.closed", WorkPermit.Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>
    /// Says which permits this one work order needs. A planner may add a need. Only an approver without a part in the work may
    /// take one away, with a reason, and never works on it afterwards. Running work rests at once when a permit is missing.
    /// </summary>
    public Task<WorkOrderPermits> RequireAsync(
        ActiveSession active, Guid workOrderId, WorkOrderPermitTypes request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        if (request.PermitTypeIds is null || request.PermitTypeIds.Count > MostTypes
            || request.PermitTypeIds.Distinct().Count() != request.PermitTypeIds.Count)
        {
            throw FieldChecks.NotSupported("permitTypeIds");
        }

        return WriteForWorkAsync(active, workOrderId, key: null, async (work, grants, token) =>
        {
            var approves = AccessRules.IsAllowed(grants, Permission.ApproveWorkPermits, work.FacilityId);
            if (!approves && !AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId))
            {
                throw PermitRefusals.Forbidden();
            }

            WorkOrderRefusals.RefuseSample(work);
            RequireOpen(work);
            var present = await context.WorkPermitRequirements
                .Where(row => row.WorkOrderId == work.Id && row.LiftedAt == null).ToListAsync(token);
            var lifted = present.FindAll(row => !request.PermitTypeIds.Contains(row.PermitTypeId));
            if (lifted.Count > 0)
            {
                if (!approves)
                {
                    throw PermitRefusals.Forbidden();
                }

                if (await context.HasPartAsync(work, active.UserId, token))
                {
                    throw PermitRefusals.OwnDecision();
                }

                CheckReason("reason", request.Reason);
            }

            var added = request.PermitTypeIds.Except(present.Select(row => row.PermitTypeId)).ToList();
            await RequireUsableAsync(added, token);
            foreach (var need in lifted)
            {
                need.LiftedAt = clock.GetUtcNow();
                need.LiftedBy = active.UserId;
                need.LiftReason = request.Reason!.Trim();
            }

            context.AddRange(added.Select(typeId => gate.OwnNeed(work, typeId, active.UserId)));
            if (lifted.Count > 0)
            {
                events.Audit(
                    "work_order.permits_lifted", WorkOrder.Subject, work.Id, active.UserId,
                    new { PermitTypeIds = lifted.Select(need => need.PermitTypeId) });
            }

            if (added.Count > 0)
            {
                events.Audit(
                    "work_order.permits_required", WorkOrder.Subject, work.Id, active.UserId, new { PermitTypeIds = added });
            }

            // The check reads the needs from the database.
            await context.SaveOrRejectAsync("version.conflict", token);
            await gate.HoldAndCountAsync(work, clock.GetUtcNow(), active.UserId, token);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await permits.DescribeWorkAsync(work, grants, active, token);
        }, cancellationToken);
    }

    private static string EventKey(WorkPermit permit) => $"work_permit:{permit.Id}:{permit.Version}";

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static RejectedException Invalid(string field, string code) =>
        new(RejectionKind.Invalid, "validation.failed") { Errors = new Dictionary<string, string[]> { [field] = [code] } };

    private static void CheckNote(string? note)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("note", note, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private static void CheckReason(string field, string? reason)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText(field, reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
    }

    private void Check(
        DateTimeOffset validFrom, DateTimeOffset validUntil, string? extraMeasures, IReadOnlyList<Guid>? crewIds)
    {
        var errors = new Dictionary<string, string[]>();
        if (validUntil <= validFrom)
        {
            errors["validUntil"] = ["work_permit.period_order"];
        }
        else if (validUntil <= clock.GetUtcNow())
        {
            errors["validUntil"] = ["work_permit.period_past"];
        }

        errors.CheckOptionalText("extraMeasures", extraMeasures, Lengths.Description);
        if (crewIds is null || crewIds.Count == 0)
        {
            errors["crewIds"] = ["required"];
        }
        else if (crewIds.Count > MostPeople || crewIds.Distinct().Count() != crewIds.Count)
        {
            errors["crewIds"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void RequireRight(PermitAction action, IReadOnlyCollection<AccessGrant> grants, WorkOrder work)
    {
        if (!PermitReader.HasRight(action, grants, work.FacilityId))
        {
            throw PermitRefusals.Forbidden();
        }
    }

    private static void RequireOpen(WorkOrder work)
    {
        if (!PermitRules.TakesPermits(work.Status))
        {
            throw WorkOrderRefusals.WrongStatus();
        }
    }

    private static void RequireStep(PermitAction action, Step step)
    {
        RequireRight(action, step.Grants, step.Work);
        if (!PermitRules.Allows(step.Permit.State, step.Permit.StartedAt is not null, action))
        {
            throw PermitRefusals.WrongState();
        }
    }

    private static WorkPermitCrewMember Member(WorkPermit permit, Guid membershipId) => new()
    {
        TenantId = permit.TenantId,
        PermitId = permit.Id,
        MembershipId = membershipId,
    };

    private WorkPermit New(
        ActiveSession active, WorkOrder work, WorkPermitTypeVersion version, DateTimeOffset validFrom,
        DateTimeOffset validUntil, string? extraMeasures, Guid? renewedFromId) => new()
        {
            Id = Guid.CreateVersion7(),
            TenantId = active.TenantId,
            WorkOrderId = work.Id,
            PermitTypeId = version.PermitTypeId,
            TypeVersionId = version.Id,
            ApplicantId = active.UserId,
            ScopeLocationId = work.LocationId,
            ScopeAssetId = work.AssetId,
            ScopeWorkTypeId = work.WorkTypeId,
            ScopeCategoryId = work.CategoryId,
            ValidFrom = validFrom,
            ValidUntil = validUntil,
            ExtraMeasures = extraMeasures,
            RenewedFromId = renewedFromId,
            CreatedAt = clock.GetUtcNow(),
        };

    /// <summary>Writes the crew. Everybody has to be somebody who may get this work, and the period fits the type.</summary>
    private async Task SetCrewAsync(
        WorkPermit permit, WorkOrder work, WorkPermitTypeVersion version, IReadOnlyList<Guid> crewIds,
        CancellationToken cancellationToken)
    {
        if (permit.ValidUntil - permit.ValidFrom > TimeSpan.FromHours(PermitTermsJson.Read(version.Terms).LongestHours))
        {
            throw Invalid("validUntil", "work_permit.period_long");
        }

        if (crewIds.Count != await assignments.TechniciansFor(work)
            .CountAsync(member => crewIds.Contains(member.Id), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("crewIds");
        }

        var present = await context.WorkPermitCrew.Where(row => row.PermitId == permit.Id).ToListAsync(cancellationToken);
        context.RemoveRange(present.Where(row => !crewIds.Contains(row.MembershipId)));
        context.AddRange(crewIds.Except(present.Select(row => row.MembershipId)).Select(member => Member(permit, member)));
    }

    /// <summary>The permit still speaks of the work, the measures and the people as they are now, and its end is ahead.</summary>
    /// <returns>The terms that count.</returns>
    private async Task<PermitTerms> RequireCurrentAsync(Step step, CancellationToken cancellationToken)
    {
        if (clock.GetUtcNow() >= step.Permit.ValidUntil)
        {
            throw PermitRefusals.OutsidePeriod();
        }

        RequireOpen(step.Work);
        switch (await gate.ContentGapOfAsync(step.Permit, step.Work, cancellationToken))
        {
            case null:
                break;
            case PermitGap.CrewUnqualified:
                throw PermitRefusals.CrewUnqualified();
            default:
                throw PermitRefusals.Outdated();
        }

        var able = assignments.TechniciansFor(step.Work).Select(member => member.Id);
        var crew = context.WorkPermitCrew.Where(row => row.PermitId == step.Permit.Id);
        if (!await crew.AnyAsync(cancellationToken)
            || await crew.AnyAsync(row => !able.Contains(row.MembershipId), cancellationToken))
        {
            throw PermitRefusals.CrewUnqualified();
        }

        return PermitTermsJson.Read(await context.WorkPermitTypeVersions.Where(row => row.Id == step.Permit.TypeVersionId)
            .Select(row => row.Terms).SingleAsync(cancellationToken));
    }

    /// <summary>The signature is a new picture of the work that this person has added, and it stands for one step only.</summary>
    private async Task RequireSignatureAsync(
        Step step, Guid fileId, Guid userId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var isUsable = await context.Files.AnyAsync(file => file.Id == fileId && file.WorkOrderId == step.Work.Id
            && file.Purpose == FilePurpose.Work && file.CreatedBy == userId && file.CreatedAt >= since
            && FileKinds.Images.Contains(file.ContentType) && file.ScanState != FileScanState.Refused
            && file.ScanState != FileScanState.Uncheckable, cancellationToken);
        if (!isUsable || await context.WorkPermits.AnyAsync(
                row => row.ApprovalFileId == fileId || row.HandBackFileId == fileId, cancellationToken)
            || await context.FieldProofs.AnyAsync(row => row.FileId == fileId, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("fileId");
        }
    }

    private void Decide(Step step, ActiveSession active, string? note, string action)
    {
        step.Permit.DecidedAt = clock.GetUtcNow();
        step.Permit.DecidedBy = active.UserId;
        step.Permit.DecisionNote = Clean(note);
        events.Audit(action, WorkPermit.Subject, step.Permit.Id, active.UserId);
        notifier.Notify(
            step.Work, EventKey(step.Permit), active.UserId,
            [new NotificationTarget(step.Permit.ApplicantId, NotificationKind.WorkPermitDecided)]);
    }

    /// <summary>
    /// The permit before a renewal ends with its start. At another place the crew has to hand the first one back, because
    /// nobody would answer for it any more.
    /// </summary>
    private async Task TakeOverAsync(
        WorkPermit permit, ActiveSession active, CancellationToken cancellationToken)
    {
        var before = await context.WorkPermits.SingleOrDefaultAsync(row => row.Id == permit.RenewedFromId, cancellationToken);
        if (before is null || !PermitRules.Allows(before.State, before.StartedAt is not null, PermitAction.Renew))
        {
            return;
        }

        if (before.StartedAt is not null
            && (before.ScopeLocationId != permit.ScopeLocationId || before.ScopeAssetId != permit.ScopeAssetId))
        {
            throw PermitRefusals.NotHandedBack();
        }

        before.State = WorkPermitState.Renewed;
        before.Version++;
        events.Audit("work_permit.replaced", WorkPermit.Subject, before.Id, active.UserId);

        // Only one permit of a type may be active at a time, so the old one has to end first.
        await context.SaveOrRejectAsync("version.conflict", cancellationToken);
    }

    private async Task RequireUsableAsync(List<Guid> typeIds, CancellationToken cancellationToken)
    {
        if (typeIds.Count != await context.WorkPermitTypes.CountAsync(row => typeIds.Contains(row.Id), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("permitTypeIds");
        }

        if (typeIds.Count != await context.WorkPermitTypes.CountAsync(row => typeIds.Contains(row.Id) && row.IsActive
            && context.WorkPermitTypeVersions.Any(version => version.PermitTypeId == row.Id), cancellationToken))
        {
            throw PermitRefusals.TypeUnpublished();
        }
    }

    private Task<WorkPermitDetails> StepAsync(
        ActiveSession active, Guid id, int version, PermitAction action, WriteKey? key, string location,
        Func<Step, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, id, key, async (step, token) =>
        {
            RequireStep(action, step);
            if (PermitReader.IsForApplicant(action) && step.Permit.ApplicantId != active.UserId)
            {
                throw PermitRefusals.Forbidden();
            }

            if (PermitReader.IsDecision(action) && !PermitRules.MayDecide(
                action, step.Permit, active.UserId, await context.HasPartAsync(step.Work, active.UserId, token)))
            {
                throw PermitRefusals.OwnDecision();
            }

            if (step.Permit.Version != version)
            {
                throw PermitRefusals.Changed();
            }

            await change(step, token);
            step.Permit.Version++;
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync(PermitRefusals.AlreadyActive, token);
            return await permits.DescribeAsync(step.Permit, step.Work, step.Grants, active, token);
        }, cancellationToken);
    }

    private Task<WorkPermitDetails> WriteAsync(
        ActiveSession active, Guid id, WriteKey? key, Func<Step, CancellationToken, Task<WorkPermitDetails>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var workOrderId = await context.WorkPermits.Where(row => row.Id == id).Select(row => (Guid?)row.WorkOrderId)
                .SingleOrDefaultAsync(token) ?? throw PermitRefusals.NotFound();
            await context.LockWorkOrderAsync(workOrderId, token);
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            return await change(
                new(await context.WorkPermits.SingleAsync(row => row.Id == id, token), work, grants), token);
        }, cancellationToken);

    private Task<T> WriteForWorkAsync<T>(
        ActiveSession active, Guid workOrderId, WriteKey? key,
        Func<WorkOrder, IReadOnlyCollection<AccessGrant>, CancellationToken, Task<T>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockWorkOrderAsync(workOrderId, token);
            return await change(await reader.FindAsync(grants, active.UserId, workOrderId, token), grants, token);
        }, cancellationToken);

    /// <summary>A permit with its locked work and the roles of the person who acts.</summary>
    private sealed record Step(WorkPermit Permit, WorkOrder Work, IReadOnlyCollection<AccessGrant> Grants);
}
