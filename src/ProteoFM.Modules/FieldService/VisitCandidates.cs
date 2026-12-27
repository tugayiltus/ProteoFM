using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.FieldService;

/// <param name="EarliestStart">The first time that is free for the whole visit.</param>
/// <param name="DistanceKilometers">
/// From the last permitted position to the place of the fault in a straight line. Null when one of them is not known or
/// the position is too old.
/// </param>
/// <param name="PositionAgeMinutes">How old the position behind the distance is.</param>
/// <param name="PositionSource">The step of a visit at which the person sent the position.</param>
/// <param name="PositionAt">When the position was measured.</param>
public sealed record VisitCandidate(
    Guid MembershipId, string Name, DateTimeOffset EarliestStart, int BookedMinutes, double? DistanceKilometers,
    int? PositionAgeMinutes, VisitStep? PositionSource, DateTimeOffset? PositionAt);

/// <summary>
/// Proposes people for a visit: the zone, the skills with their qualifications and the free time decide. The distance only
/// sorts people who are free at the same time. Nobody is left out because they did not allow a position (ADR-0056).
/// </summary>
public sealed class VisitCandidates(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, AssignmentAssistant assistant,
    FieldDayReader day, PersonDirectory people)
{
    /// <summary>An older position says nothing about where somebody starts.</summary>
    private const int OldestPositionMinutes = 120;

    /// <param name="minutes">How long the visit takes. Left out: the estimate of the work.</param>
    public Task<IReadOnlyList<VisitCandidate>> ListAsync(
        ActiveSession active, Guid workOrderId, int? minutes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await works.FindAsync(grants, active.UserId, workOrderId, token);
            ScheduleReader.RequireFacility(grants, work.FacilityId);
            var length = minutes ?? work.EstimateMinutes
                ?? throw new RejectedException(RejectionKind.Mismatch, ScheduleRefusals.EstimateMissing);
            if (length is < 1 or > BookingRules.LongestBooking)
            {
                throw FieldChecks.NotSupported("minutes");
            }

            var view = await assistant.ReadCandidatesAsync(work, length, [], token);
            var able = view.People.Where(row => row.IsSuitable).ToList();
            var ids = able.ConvertAll(row => row.MembershipId);
            var names = (await people.ReadAsync(ids, token)).ToDictionary(row => row.Id, row => row.Name);
            var place = await context.ServiceCalls.Where(row => row.WorkOrderId == work.Id)
                .Select(row => new { row.Latitude, row.Longitude }).SingleOrDefaultAsync(token);
            var point = MapPoint.From(place?.Latitude, place?.Longitude);
            var positions = point is null ? [] : await day.PositionsAsync(
                ids, work.FacilityId, grants, active.UserId, view.Now.AddMinutes(-OldestPositionMinutes),
                view.Now.AddMinutes(1), view.Now, token);
            IReadOnlyList<VisitCandidate> found = [.. able.Select(row =>
            {
                var position = positions.GetValueOrDefault(row.MembershipId);
                return new VisitCandidate(
                    row.MembershipId, names[row.MembershipId], row.EarliestStart!.Value, row.BookedMinutes,
                    position is null ? null : point!.KilometersTo(position.Point), position?.AgeMinutes,
                    position?.Step, position?.MeasuredAt);
            })
                .OrderBy(row => row.EarliestStart).ThenBy(row => row.DistanceKilometers ?? double.MaxValue)
                .ThenBy(row => row.BookedMinutes).ThenBy(row => row.MembershipId)];
            return found;
        }, cancellationToken);
    }
}
