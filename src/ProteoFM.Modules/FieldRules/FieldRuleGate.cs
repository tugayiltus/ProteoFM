using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.FieldRules;

/// <summary>What the person who creates work brings along for the conditions of the type.</summary>
/// <param name="Declared">The conditions whose document was read or whose video was watched.</param>
/// <param name="Position">Where the person is. It is used only when a condition asks for the place.</param>
public sealed record CreationProof(IReadOnlyList<Guid>? Declared = null, Position? Position = null)
{
    /// <summary>
    /// The part that names a request. A second try measures again, and it has to find the work of the first one. No
    /// coordinate reaches the stored fingerprint this way.
    /// </summary>
    public CreationProof WithoutPosition() => this with { Position = null };
}

/// <summary>Work that is about to be created.</summary>
internal sealed record WorkToCreate(
    Guid Id, Guid TenantId, Guid FacilityId, Guid? AssetId, Guid WorkTypeId, Guid UserId, CreationProof? Proof);

/// <summary>
/// The only place that decides whether work may be created, started, passed a step or handed in under the field rules of its
/// type, and whether a visit for it may begin. Work without rules passes, and so do samples.
/// </summary>
public sealed class FieldRuleGate(
    ProteoDbContext context, TenantContext current, PlaceChecker places, EventRecorder events, TimeProvider clock)
{
    /// <summary>Checks the conditions for new work and records what was declared for them.</summary>
    /// <returns>The version that the work keeps. Null when its type has no rules.</returns>
    internal async Task<Guid?> CreateAsync(WorkToCreate work, CancellationToken cancellationToken)
    {
        if (current.SampleSetId is not null
            || await context.NewestFieldRulesAsync(work.WorkTypeId, cancellationToken) is not { } versionId)
        {
            return null;
        }

        var conditions = await ConditionsAsync(versionId, FieldStage.Create, cancellationToken);
        if (conditions.Count == 0)
        {
            return versionId;
        }

        var now = clock.GetUtcNow();
        var declared = work.Proof?.Declared ?? [];
        List<FieldProof> proofs =
        [
            .. from condition in conditions
               where condition.Kind is FieldConditionKind.DocumentRead or FieldConditionKind.VideoWatched
                   && declared.Contains(condition.Id)
               select new FieldProof
               {
                   Id = Guid.CreateVersion7(),
                   TenantId = work.TenantId,
                   WorkOrderId = work.Id,
                   FieldRuleVersionId = versionId,
                   ConditionId = condition.Id,
                   Kind = condition.Kind,
                   RecordedBy = work.UserId,
                   RecordedAt = now,
               },
        ];
        var place = new PlaceToCheck(work.Id, work.TenantId, work.FacilityId, work.AssetId, versionId, work.UserId);
        List<PlaceCheck> checks = [];
        foreach (var condition in conditions.Where(one => one.Kind == FieldConditionKind.Place))
        {
            if (work.Proof?.Position is { } position)
            {
                checks.Add(await places.CheckAsync(place, condition, position, cancellationToken));
            }
        }

        ThrowIfAny(
            conditions,
            await PersonAsync(work.UserId, cancellationToken) with
            {
                Proofs = proofs,
                Places = checks,
                FacilityId = work.FacilityId,
                AssetId = work.AssetId,
                Now = now,
            });
        context.AddRange(proofs);
        return versionId;
    }

    /// <summary>
    /// The version for work whose type changes. Nobody was asked for a place or a declaration of the new type, so only
    /// its conditions about the person are checked. Work that was started before keeps its version. Nobody takes the
    /// conditions off work that is their own, and every change of the version stands in the history.
    /// </summary>
    internal async Task<Guid?> ChangeTypeAsync(
        WorkOrder work, Guid workTypeId, Guid userId, CancellationToken cancellationToken)
    {
        if (work.WorkTypeId == workTypeId || work.RoundStartedAt is not null || work.SampleSetId is not null)
        {
            return work.FieldRuleVersionId;
        }

        if ((await ConditionsOfAsync(work, cancellationToken)).Count > 0
            && await IsAssigneeAsync(work, userId, cancellationToken))
        {
            throw FieldRuleRefusals.OwnException();
        }

        var versionId = await context.NewestFieldRulesAsync(workTypeId, cancellationToken);
        if (versionId is { } newest)
        {
            var conditions = await ConditionsAsync(newest, FieldStage.Create, cancellationToken);
            ThrowIfAny(
                [.. conditions.Where(condition =>
                    condition.Kind is FieldConditionKind.AllowedGroups or FieldConditionKind.AuthorizedPerson)],
                await PersonAsync(userId, cancellationToken));
        }

        if (versionId != work.FieldRuleVersionId)
        {
            events.Audit(
                "work_order.field_rules_changed", WorkOrder.Subject, work.Id, userId,
                new { from = work.FieldRuleVersionId, to = versionId });
        }

        return versionId;
    }

    /// <summary>True for the person the work is given to, whatever roles they have.</summary>
    internal Task<bool> IsAssigneeAsync(WorkOrder work, Guid userId, CancellationToken cancellationToken) =>
        context.Memberships.AnyAsync(row => row.Id == work.AssigneeId && row.UserId == userId, cancellationToken);

    /// <summary>Refuses the start, a step or the hand-in while a condition of this stage is missing.</summary>
    internal async Task RequireAsync(
        WorkOrder work, FieldStage stage, Guid userId, string? solution, CancellationToken cancellationToken)
    {
        var conditions = (await ConditionsOfAsync(work, cancellationToken))
            .Where(condition => condition.Stage == stage).ToList();
        if (conditions.Count > 0)
        {
            ThrowIfAny(conditions, await FactsAsync(work, userId, solution, cancellationToken));
        }
    }

    /// <summary>
    /// Refuses the arrival of a visit while the place that the start asks for is not proven. Pictures and measurements are
    /// made after the arrival, so they wait for the start, the steps and the hand-in. Only the person who has begun this
    /// round, or has proven the place in it, is not asked again. A start of somebody else or of an earlier round proves nothing.
    /// </summary>
    internal async Task RequireArrivalAsync(WorkOrder work, Guid userId, CancellationToken cancellationToken)
    {
        var conditions = (await ConditionsOfAsync(work, cancellationToken))
            .Where(condition => condition is { Stage: FieldStage.Start, Kind: FieldConditionKind.Place }).ToList();
        var isBegun = IsBegun(work);
        if (conditions.Count == 0 || (isBegun && await HasBegunRoundAsync(work, userId, cancellationToken)))
        {
            return;
        }

        var facts = await FactsAsync(work, userId, solution: null, cancellationToken);
        // In begun work a proof of this round does not get too old. Without a present time, no check has an age.
        ThrowIfAny(conditions, isBegun ? facts with { Now = default } : facts);
    }

    internal static bool IsBegun(WorkOrder work) => work.Status is WorkOrderStatus.InProgress or WorkOrderStatus.OnHold;

    /// <summary>
    /// The start that begins a round starts the timer at the same moment. A return and a reopening begin a round without a
    /// timer, and a timer that goes on after a hold has another time.
    /// </summary>
    private Task<bool> HasBegunRoundAsync(WorkOrder work, Guid userId, CancellationToken cancellationToken) =>
        context.TimeEntries.AnyAsync(
            row => row.WorkOrderId == work.Id && row.UserId == userId && row.Kind == TimeEntryKind.Timer
                && row.StartedAt == work.RoundStartedAt,
            cancellationToken);

    /// <summary>Refuses a step of an inspection. One that belongs to no work has no field rules.</summary>
    internal async Task RequireStepAsync(Guid? workOrderId, Guid userId, CancellationToken cancellationToken)
    {
        if (workOrderId is { } id)
        {
            var work = await context.WorkOrders.SingleAsync(row => row.Id == id, cancellationToken);
            await RequireAsync(work, FieldStage.Step, userId, solution: null, cancellationToken);
        }
    }

    /// <summary>Everything that the rules ask of this work. Empty for work without rules and for samples.</summary>
    internal async Task<IReadOnlyList<FieldCondition>> ConditionsOfAsync(
        WorkOrder work, CancellationToken cancellationToken) =>
        work.SampleSetId is null && work.FieldRuleVersionId is { } versionId
            ? await ConditionsAsync(versionId, stage: null, cancellationToken)
            : [];

    internal async Task<IReadOnlyList<FieldCondition>> ConditionsAsync(
        Guid versionId, FieldStage? stage, CancellationToken cancellationToken)
    {
        var definition = await context.FieldRuleVersions.Where(row => row.Id == versionId)
            .Select(row => row.Definition).SingleAsync(cancellationToken);
        return [.. FieldRuleJson.Read(definition).Where(condition => stage is null || condition.Stage == stage)];
    }

    /// <param name="isOnlyShown">
    /// Nobody has the work yet, and the facts are only for a page. Then an exception is also shown to the planner who gave it.
    /// For the work itself the own exception never counts.
    /// </param>
    internal async Task<FieldFacts> FactsAsync(
        WorkOrder work, Guid userId, string? solution, CancellationToken cancellationToken, bool isOnlyShown = false)
    {
        var usable = UsableFilesOf(work, userId);
        var signatures = context.SignaturesOf(work.Id);
        var types = await usable.Where(file => !signatures.Contains(file.Id))
            .Select(file => file.ContentType).Distinct().ToListAsync(cancellationToken);
        var since = StartOf(work);
        var proofs = await context.FieldProofs.AsNoTracking()
            .Where(row => row.WorkOrderId == work.Id && row.FieldRuleVersionId == work.FieldRuleVersionId
                && row.RecordedBy == userId && row.RecordedAt >= since
                && (row.FileId == null || usable.Any(file => file.Id == row.FileId)))
            .ToListAsync(cancellationToken);
        var checks = await context.PlaceChecks.AsNoTracking()
            .Where(row => row.WorkOrderId == work.Id && row.FieldRuleVersionId == work.FieldRuleVersionId
                && row.CheckedBy == userId && row.CheckedAt >= since)
            .ToListAsync(cancellationToken);
        var releases = await context.FieldRuleReleases.AsNoTracking()
            .Where(row => row.WorkOrderId == work.Id && row.FieldRuleVersionId == work.FieldRuleVersionId
                && (isOnlyShown || row.GrantedBy != userId))
            .OrderBy(row => row.GrantedAt).ToListAsync(cancellationToken);
        return await PersonAsync(userId, cancellationToken) with
        {
            Proofs = proofs,
            Releases = releases,
            Places = checks,
            FacilityId = work.FacilityId,
            AssetId = work.AssetId,
            Now = clock.GetUtcNow(),
            HasEvidence = types.Exists(type => !FileKinds.IsSound(type)),
            HasSound = types.Exists(FileKinds.IsSound),
            Solution = solution,
        };
    }

    /// <summary>Files that this person added to the work in this round. What the check for harm refused does not count.</summary>
    internal IQueryable<StoredFile> UsableFilesOf(WorkOrder work, Guid userId)
    {
        var since = StartOf(work);
        return context.Files.Where(file => file.WorkOrderId == work.Id && file.Purpose == FilePurpose.Work
            && file.CreatedBy == userId && file.CreatedAt >= since
            && file.ScanState != FileScanState.Refused && file.ScanState != FileScanState.Uncheckable);
    }

    private static DateTimeOffset StartOf(WorkOrder work) => work.RoundStartedAt ?? work.CreatedAt;

    private async Task<FieldFacts> PersonAsync(Guid userId, CancellationToken cancellationToken)
    {
        var memberId = await context.Memberships.Where(row => row.UserId == userId && row.IsActive)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken);
        var teams = await context.TeamMembers.Where(row => row.MembershipId == memberId)
            .Join(context.Teams.Where(team => team.IsActive), row => row.TeamId, team => team.Id, (_, team) => team.Id)
            .ToListAsync(cancellationToken);
        var departments = await context.DepartmentMembers.Where(row => row.MembershipId == memberId)
            .Join(
                context.Departments.Where(department => department.IsActive), row => row.DepartmentId,
                department => department.Id, (_, department) => department.Id)
            .ToListAsync(cancellationToken);
        return new FieldFacts(memberId, teams, departments, []);
    }

    private static void ThrowIfAny(IReadOnlyList<FieldCondition> conditions, FieldFacts facts)
    {
        var missing = conditions.Select(condition => (condition.Id, Code: facts.RefusalOf(condition)))
            .Where(one => one.Code is not null).ToList();
        if (missing.Count > 0)
        {
            throw new RejectedException(RejectionKind.Mismatch, missing[0].Code!)
            {
                Errors = missing.ToDictionary(one => one.Id.ToString(), one => new[] { one.Code! }),
            };
        }
    }
}
