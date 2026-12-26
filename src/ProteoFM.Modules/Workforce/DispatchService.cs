using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <param name="WorkOrderIds">From 1 to 50 pieces of work, in the order in which they get their time.</param>
public sealed record DispatchQuestion(Guid FacilityId, IReadOnlyList<Guid> WorkOrderIds);

/// <summary>What the assistant would do with one piece of work.</summary>
/// <param name="Refusal">Why the work is left out, as an error code. Then the rest is empty.</param>
/// <param name="BookedMinutes">What the person has booked in the next 14 days.</param>
/// <param name="Before">The load of the shift now, with the proposals above this one.</param>
/// <param name="After">The load of the shift with this work.</param>
/// <param name="Skills">The names of the skills that the work needs and the person has.</param>
public sealed record DispatchProposal(
    Guid WorkOrderId, int Version, string Number, string Title, string? Refusal, PersonItem? Person,
    DateTimeOffset? StartsAt, int? Minutes, int BookedMinutes, ShiftLoad? Before, ShiftLoad? After,
    IReadOnlyList<string> Skills);

/// <param name="PolicyVersion">Goes back with the dispatch. A changed policy refuses it.</param>
public sealed record DispatchPlan(
    AssignmentMode Mode, int PolicyVersion, string TimeZone, IReadOnlyList<DispatchProposal> Items);

/// <param name="Version">The version of the work that the planner has seen.</param>
public sealed record DispatchItem(
    Guid Id, [property: JsonRequired] int Version, Guid MembershipId, DateTimeOffset StartsAt, int? Minutes);

/// <param name="PolicyVersion">The version from the plan.</param>
public sealed record Dispatch(
    Guid FacilityId, [property: JsonRequired] int PolicyVersion, IReadOnlyList<DispatchItem> Items);

/// <summary>Proposes people for several pieces of work, and gives the work out after the planner agreed.</summary>
public sealed class DispatchService(
    ProteoDbContext context, OrganizationAccess access, AssignmentAssistant assistant, BookingService bookings,
    BookingRules rules, BulkService bulk, WorkOrderReader reader, PersonDirectory people, PersonTimeReader times)
{
    /// <summary>Changes nothing. Each proposal counts the time that the ones before it would take.</summary>
    public Task<DispatchPlan> PreviewAsync(
        ActiveSession active, DispatchQuestion question, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(question);
        var ids = question.WorkOrderIds;
        BulkService.RequireItems(ids?.Select(id => new BulkItem(id, 0)).ToList());
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, question.FacilityId))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var policy = await context.ReadPolicyAsync(question.FacilityId, token);
            RequireOn(policy);
            var found = await reader.Visible(grants, active.UserId).AsNoTracking()
                .Where(row => ids!.Contains(row.Id) && row.FacilityId == question.FacilityId)
                .ToDictionaryAsync(row => row.Id, token);
            if (found.Count != ids!.Count)
            {
                throw new RejectedException(RejectionKind.NotFound, "resource.not_found");
            }

            var proposals = new List<(WorkOrder Work, AssignmentProposal Proposal)>(ids.Count);
            var planned = new List<PlannedSlot>(ids.Count);
            foreach (var work in ids.Select(id => found[id]))
            {
                var proposal = IsWaiting(work)
                    ? await assistant.ProposeAsync(work, planned, token)
                    : new AssignmentProposal(WorkOrderRefusals.WrongStatus().Code);
                proposals.Add((work, proposal));
                if (proposal is { MembershipId: { } member, Time: { } time })
                {
                    planned.Add(new PlannedSlot(member, time));
                }
            }

            var names = (await people.ReadAsync(
                [.. planned.Select(slot => slot.MembershipId).Distinct()], token)).ToDictionary(person => person.Id);
            var skills = await rules.SkillsForAsync([.. found.Values.Select(row => row.WorkTypeId).Distinct()], token);
            return new DispatchPlan(
                policy.Mode, policy.Version, (await times.ZoneOfAsync(question.FacilityId, token)).Id,
                [.. proposals.Select(row => new DispatchProposal(
                    row.Work.Id, row.Work.Version, row.Work.Number, row.Work.Title, row.Proposal.Refusal,
                    row.Proposal.MembershipId is { } member ? names.GetValueOrDefault(member) : null,
                    row.Proposal.Time?.StartsAt, row.Proposal.Time?.Minutes, row.Proposal.BookedMinutes,
                    row.Proposal.Before, row.Proposal.After,
                    [.. skills.Where(skill => skill.WorkTypeIds.Contains(row.Work.WorkTypeId))
                        .Select(skill => skill.Name)]))]);
        }, cancellationToken);
    }

    /// <summary>
    /// Gives out each piece of work in a transaction of its own. One that cannot be done stays as it was and comes back
    /// with the reason. A repeat with the same key does nothing twice.
    /// </summary>
    public Task<IReadOnlyList<BulkResult>> DispatchAsync(
        ActiveSession active, Dispatch dispatch, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        List<BulkItem>? items = dispatch.Items?.Select(item => item is null ? null! : new BulkItem(item.Id, item.Version))
            .ToList();
        BulkService.RequireItems(items);
        var wanted = dispatch.Items!.ToDictionary(item => item.Id);
        return bulk.RunAsync(active, items, key, collection, (item, itemKey) =>
        {
            var row = wanted[item.Id];
            return bookings.BookAsync(
                active, new NewBooking(row.Id, row.Version, row.MembershipId, row.StartsAt, row.Minutes), itemKey,
                collection, (work, token) => RequirePolicyAsync(work, dispatch, token), cancellationToken);
        }, cancellationToken);
    }

    private static bool IsWaiting(WorkOrder work) =>
        work is { AssigneeId: null, SampleSetId: null, Status: WorkOrderStatus.Open };

    private static void RequireOn(AssignmentPolicyItem policy)
    {
        if (policy.Mode is AssignmentMode.Off)
        {
            throw ScheduleRefusals.Refuse(ScheduleRefusals.AssignmentOff);
        }
    }

    private async Task RequirePolicyAsync(WorkOrder work, Dispatch dispatch, CancellationToken cancellationToken)
    {
        if (work.FacilityId != dispatch.FacilityId)
        {
            throw WorkOrderRefusals.WrongTarget("facilityId");
        }

        var policy = await context.ReadPolicyAsync(dispatch.FacilityId, cancellationToken);
        RequireOn(policy);
        if (policy.Version != dispatch.PolicyVersion)
        {
            throw ScheduleRefusals.Refuse(ScheduleRefusals.PolicyChanged);
        }

        if (!IsWaiting(work))
        {
            throw WorkOrderRefusals.WrongStatus();
        }
    }
}
