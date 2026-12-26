using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>One step before the last approval.</summary>
/// <param name="ApproverId">The membership of the approver.</param>
/// <param name="IsMine">Whether the person who reads is the approver.</param>
/// <param name="MayDecide">False when the approver has lost the right, so that others can pass the step on.</param>
/// <param name="OpenedAt">Since when the approver is asked. Empty while an earlier step is open.</param>
/// <param name="Reason">What the approver wrote.</param>
/// <param name="Transfers">How the step came to this approver, the oldest first. Empty when the rule named this person.</param>
public sealed record ApprovalStepItem(
    Guid Id, int Position, Guid ApproverId, string ApproverName, bool IsMine, bool MayDecide,
    DateTimeOffset? OpenedAt, DateTimeOffset? DueAt, DateTimeOffset? DecidedAt, ApprovalDecision? Decision, string? Reason,
    IReadOnlyList<ApprovalStepTransfer> Transfers);

/// <summary>One time that a step was passed on. A name is empty when the person is not a member any more.</summary>
/// <param name="FromName">Who had the step before.</param>
/// <param name="ToName">Who got it.</param>
/// <param name="ActorName">Who passed it on.</param>
/// <param name="PassedOnAt">When.</param>
/// <param name="Reason">Why, for the organization.</param>
public sealed record ApprovalStepTransfer(
    string? FromName, string? ToName, string? ActorName, DateTimeOffset PassedOnAt, string Reason);

/// <summary>
/// Reads the steps of requests for the people who plan. The callers check that the person may manage the work.
/// </summary>
public sealed class ApprovalStepReader(ProteoDbContext context, WorkOrderAccess people, PersonDirectory directory)
{
    /// <summary>The steps of each request in their order. A request without steps is missing.</summary>
    internal async Task<ILookup<Guid, ApprovalStepItem>> ReadAsync(
        IReadOnlyCollection<WorkOrder> requests, Guid userId, CancellationToken cancellationToken)
    {
        var ids = requests.Select(row => row.Id).ToList();
        var steps = await context.RequestApprovalSteps.AsNoTracking().Where(row => ids.Contains(row.WorkOrderId))
            .OrderBy(row => row.Position).ToListAsync(cancellationToken);
        if (steps.Count == 0)
        {
            return Enumerable.Empty<ApprovalStepItem>().ToLookup(_ => Guid.Empty);
        }

        var transfers = await context.AuditEvents.AsNoTracking()
            .Where(row => row.SubjectType == WorkOrder.Subject && ids.Contains(row.SubjectId)
                && row.Action == StepRecord.Action)
            .OrderBy(row => row.OccurredAt).ThenBy(row => row.Id)
            .Select(row => new
            {
                row.Details,
                row.OccurredAt,
                ActorName = context.MemberProfiles.Where(profile => profile.UserId == row.ActorUserId)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var moves = transfers.Select(row => (Record: StepRecord.Read(row.Details), row.OccurredAt, row.ActorName)).ToList();
        var own = await context.Memberships.Where(row => row.UserId == userId).Select(row => row.Id)
            .SingleOrDefaultAsync(cancellationToken);
        var approverIds = steps.Select(step => step.ApproverId).Distinct().ToList();
        var memberIds = moves.SelectMany(move => new[] { move.Record.FromId, move.Record.ToId }).OfType<Guid>()
            .Concat(approverIds).Distinct().ToList();
        var names = (await directory.ReadAsync(memberIds, cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        string? NameOf(Guid? member) => member is { } known ? names.GetValueOrDefault(known) : null;

        var movesOf = moves.ToLookup(
            move => move.Record.StepId,
            move => new ApprovalStepTransfer(
                NameOf(move.Record.FromId), NameOf(move.Record.ToId), move.ActorName, move.OccurredAt, move.Record.Reason));
        var placeOf = requests.ToDictionary(row => row.Id, row => (row.FacilityId, row.CategoryId));

        // One question for each pair, because a page mostly holds many requests of few categories.
        var deciders = new Dictionary<(Guid FacilityId, Guid? CategoryId), HashSet<Guid>>();
        foreach (var place in steps.Select(step => placeOf[step.WorkOrderId]).Distinct())
        {
            deciders[place] = await people.DecidersOf(place.FacilityId, place.CategoryId)
                .Where(member => approverIds.Contains(member.Id)).Select(member => member.Id)
                .ToHashSetAsync(cancellationToken);
        }

        return steps.ToLookup(step => step.WorkOrderId, step => new ApprovalStepItem(
            step.Id, step.Position, step.ApproverId, NameOf(step.ApproverId) ?? string.Empty,
            step.ApproverId == own, deciders[placeOf[step.WorkOrderId]].Contains(step.ApproverId), step.OpenedAt, step.DueAt, step.DecidedAt,
            step.Decision, step.Reason, [.. movesOf[step.Id]]));
    }
}
