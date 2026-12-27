using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.FieldService;

/// <summary>Which visits of the own person the list shows.</summary>
public enum VisitView
{
    /// <summary>What is planned or not finished yet, the next first.</summary>
    Open,

    /// <summary>What is finished or cancelled, the latest first.</summary>
    Past,
}

/// <param name="PlaceNote">Where the fault is, in the words of the caller.</param>
/// <param name="Point">The point of the fault. It is not the position of a device.</param>
public sealed record VisitWork(WorkOrderItem Work, string? PlaceNote, MapPoint? Point);

/// <param name="Work">Null when the person may not see the work. The time is taken all the same.</param>
/// <param name="PersonName">Null when the person is not a member any more.</param>
/// <param name="Minutes">How long the person was there. It is not working time.</param>
/// <param name="ClosedAt">When somebody else ended the visit. Nobody knows when the person left, so there is no duration.</param>
/// <param name="ClosedByName">Null when nobody else ended it, when that person is not a member any more, or without <paramref name="Work"/>.</param>
/// <param name="CloseReason">The words of the planner who ended it. Null without <paramref name="Work"/>.</param>
/// <param name="KeptPositions">
/// The actions whose position was kept. Only for the person of the visit. A position with an impossible time is not kept.
/// </param>
/// <param name="IsMine">True when this person arrives and finishes.</param>
/// <param name="Version">Has to come back with an arrival or an end.</param>
public sealed record VisitItem(
    Guid Id, VisitWork? Work, Guid MembershipId, string? PersonName, DateTimeOffset PlannedStartAt,
    DateTimeOffset PlannedEndAt, VisitState State, DateTimeOffset? ArrivedAt, DateTimeOffset? FinishedAt, int? Minutes,
    string? Note, DateTimeOffset? ClosedAt, string? ClosedByName, VisitClosing? Closing, string? CloseReason,
    IReadOnlyList<VisitStep>? KeptPositions, bool IsMine, Guid BookingId, int BookingVersion, int Version);

/// <summary>Reads visits. What a person sees of the work is decided by <see cref="WorkOrderReader"/>.</summary>
public sealed class VisitReader(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader works, PersonDirectory people)
{
    public Task<VisitItem> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var visit = await context.Visits.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, token);
            var item = visit is null ? null : await DescribeAsync(visit, grants, active.UserId, token);
            return item is { IsMine: true } or { Work: not null }
                ? item
                : throw new RejectedException(RejectionKind.NotFound, "not_found");
        }, cancellationToken);
    }

    /// <summary>
    /// The visits of the signed-in person. One that waits at a site where they are no longer a technician is not open: they
    /// cannot begin it.
    /// </summary>
    public Task<Page<VisitItem>> ListOwnAsync(
        ActiveSession active, VisitView view, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var isOpen = view is VisitView.Open;
            var technician = grants.OfType<Grant>().Where(grant => grant.Role == Role.Technician).ToList();
            var isEverywhere = technician.Exists(grant => grant.FacilityId is null);
            var sites = technician.ConvertAll(grant => grant.FacilityId);
            var rows = context.Visits.AsNoTracking()
                .Join(OwnBookings(active.UserId), visit => visit.BookingId, booking => booking.Id,
                    (visit, booking) => new
                    {
                        Visit = visit,
                        booking.StartsAt,
                        IsWaiting = booking.ReleasedAt == null && (isEverywhere || context.WorkOrders.Any(work =>
                            work.Id == booking.WorkOrderId && sites.Contains(work.FacilityId))),
                    })
                .Where(row => isOpen
                    == (row.Visit.FinishedAt == null && row.Visit.ClosedAt == null
                        && (row.Visit.ArrivedAt != null || row.IsWaiting)));
            var sorted = isOpen
                ? rows.OrderBy(row => row.StartsAt).ThenBy(row => row.Visit.Id)
                : rows.OrderByDescending(row => row.StartsAt).ThenByDescending(row => row.Visit.Id);
            var found = await sorted.Skip(page.Offset).Take(page.Size).Select(row => row.Visit).ToListAsync(token);
            return new Page<VisitItem>(
                await DescribeAsync(found, grants, active.UserId, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The visits for one piece of work, the latest first.</summary>
    public Task<IReadOnlyList<VisitItem>> ListForWorkAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await works.FindAsync(grants, active.UserId, workOrderId, token);
            var found = await context.Visits.AsNoTracking()
                .Join(context.Bookings.Where(row => row.WorkOrderId == work.Id), visit => visit.BookingId,
                    booking => booking.Id, (visit, booking) => new { Visit = visit, booking.StartsAt })
                .OrderByDescending(row => row.StartsAt).ThenByDescending(row => row.Visit.Id)
                .Select(row => row.Visit).ToListAsync(token);
            return await DescribeAsync(found, grants, active.UserId, token);
        }, cancellationToken);
    }

    internal IQueryable<Booking> OwnBookings(Guid userId) => context.Bookings.Where(row =>
        context.Memberships.Any(member => member.Id == row.MembershipId && member.UserId == userId));

    internal async Task<VisitItem> DescribeAsync(
        Visit visit, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken) =>
        (await DescribeAsync([visit], grants, userId, cancellationToken))[0];

    internal async Task<IReadOnlyList<VisitItem>> DescribeAsync(
        List<Visit> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var bookingIds = rows.ConvertAll(row => row.BookingId);
        var bookings = await context.Bookings.AsNoTracking().Where(row => bookingIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var workIds = bookings.Values.Select(row => row.WorkOrderId).Distinct().ToList();
        var seen = await works.VisibleOrNone(grants, userId).AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToListAsync(cancellationToken);
        var items = (await works.ToItemsAsync(seen, cancellationToken)).ToDictionary(row => row.Id);
        var calls = await context.ServiceCalls.AsNoTracking().Where(row => workIds.Contains(row.WorkOrderId))
            .Select(row => new { row.WorkOrderId, row.PlaceNote, row.Latitude, row.Longitude })
            .ToDictionaryAsync(row => row.WorkOrderId, cancellationToken);
        var personIds = bookings.Values.Select(row => row.MembershipId).Distinct().ToList();
        var names = (await people.ReadAsync(personIds, cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        var closerIds = rows.Where(row => row.ClosedBy is not null).Select(row => row.ClosedBy!.Value).Distinct().ToList();
        var closers = await context.MemberProfiles.Where(row => closerIds.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
        var visitIds = rows.ConvertAll(row => row.Id);
        var kept = (await context.VisitPositions.Where(row => visitIds.Contains(row.VisitId))
            .Select(row => new { row.VisitId, row.Step }).ToListAsync(cancellationToken))
            .ToLookup(row => row.VisitId, row => row.Step);
        var own = await context.Memberships.Where(row => row.UserId == userId).Select(row => row.Id)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row =>
        {
            var booking = bookings[row.BookingId];
            var call = calls.GetValueOrDefault(booking.WorkOrderId);
            var work = items.GetValueOrDefault(booking.WorkOrderId) is { } item
                ? new VisitWork(item, call?.PlaceNote, MapPoint.From(call?.Latitude, call?.Longitude))
                : null;
            var isMine = own.Contains(booking.MembershipId);
            var isSilent = work is null && !isMine;
            return new VisitItem(
                row.Id, work, booking.MembershipId, names.GetValueOrDefault(booking.MembershipId), booking.StartsAt,
                booking.EndsAt, row.StateOf(booking.ReleasedAt is not null),
                row.ArrivedAt, row.FinishedAt,
                row.ArrivedAt is { } from && row.FinishedAt is { } to ? WorkTimer.MinutesBetween(from, to) : null,
                isSilent ? null : row.Note, row.ClosedAt,
                work is not null && row.ClosedBy is { } closer ? closers.GetValueOrDefault(closer) : null, row.Closing,
                work is null ? null : row.CloseReason, isMine ? [.. kept[row.Id].Order()] : null, isMine, booking.Id, booking.Version, row.Version);
        })];
    }
}
