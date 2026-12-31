using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Purchasing;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Costs;

/// <summary>
/// Writes the line of cost together with the thing that costs something. The caller saves, so either both exist or none.
/// Work of a trial set costs nothing.
/// </summary>
public sealed class CostRecorder(ProteoDbContext context, TimeProvider clock)
{
    internal const decimal MinutesPerHour = 60;

    private sealed record Place(
        Guid Id, Guid FacilityId, string TimeZone, Guid? AssetId, Guid? DepartmentId, Guid WorkTypeId, bool IsSample);

    /// <summary>
    /// Counts ended time at the rate of its first day. Time without a rate gets no line; the first rate that fits it counts it
    /// later.
    /// </summary>
    internal async Task CountTimeAsync(IReadOnlyCollection<TimeEntry> entries, CancellationToken cancellationToken)
    {
        var ended = entries.Where(row => row.Minutes > 0).ToList();
        if (ended.Count == 0)
        {
            return;
        }

        var rates = await context.CostRates.AsNoTracking().ToListAsync(cancellationToken);
        if (rates.Count > 0)
        {
            await CountTimeAsync(ended, rates, cancellationToken);
        }
    }

    /// <summary>Counts the time that had no rate until now. A line that exists stays as it is.</summary>
    /// <param name="added">The rate that the caller adds and has not saved.</param>
    internal async Task CountOpenTimeAsync(RateVersion added, CancellationToken cancellationToken)
    {
        var open = await context.TimeEntries.AsNoTracking()
            .Where(row => row.Minutes > 0 && !context.CostEntries.Any(line => line.TimeEntryId == row.Id))
            .ToListAsync(cancellationToken);
        var rates = await context.CostRates.AsNoTracking().ToListAsync(cancellationToken);
        await CountTimeAsync(open, [.. rates, added], cancellationToken);
    }

    internal async Task CountIssueAsync(StockMovement issue, CancellationToken cancellationToken)
    {
        if (issue is { WorkOrderId: { } workOrderId, UnitCost: { } price, Currency: { } currency })
        {
            var place = (await PlacesAsync([workOrderId], cancellationToken))[workOrderId];
            AddPart(issue, place, price, currency, PurchaseMoney.Round(price * -issue.Quantity));
        }
    }

    /// <summary>
    /// A return is worth what its issue was worth, whatever the part costs today. The amounts follow the sum of all returns, so
    /// a complete return leaves exactly nothing.
    /// </summary>
    internal async Task CountReturnAsync(
        StockMovement issue, StockMovement back, decimal returnedBefore, CancellationToken cancellationToken)
    {
        var counted = await context.CostEntries.AsNoTracking()
            .SingleOrDefaultAsync(row => row.MovementId == issue.Id, cancellationToken);
        if (counted is not { UnitPrice: { } price, WorkOrderId: { } workOrderId })
        {
            return;
        }

        var place = (await PlacesAsync([workOrderId], cancellationToken))[workOrderId];
        var before = PurchaseMoney.Round(price * returnedBefore);
        AddPart(
            back, place with { AssetId = counted.AssetId, DepartmentId = counted.DepartmentId }, price, counted.Currency,
            before - PurchaseMoney.Round(price * (returnedBefore + back.Quantity)));
    }

    private void AddPart(StockMovement movement, Place place, decimal price, string currency, decimal amount)
    {
        if (place.IsSample || amount == 0)
        {
            return;
        }

        context.Add(new CostEntry
        {
            Id = Guid.CreateVersion7(),
            TenantId = movement.TenantId,
            FacilityId = place.FacilityId,
            AssetId = place.AssetId,
            WorkOrderId = place.Id,
            DepartmentId = place.DepartmentId,
            Kind = CostKind.Part,
            CostOn = TimeZoneInfo.FindSystemTimeZoneById(place.TimeZone).DayOf(movement.MovedAt),
            Amount = amount,
            Currency = currency,
            Quantity = -movement.Quantity,
            UnitPrice = price,
            PartId = movement.PartId,
            MovementId = movement.Id,
            CreatedAt = clock.GetUtcNow(),
        });
    }

    private async Task CountTimeAsync(
        List<TimeEntry> entries, IReadOnlyCollection<RateVersion> rates, CancellationToken cancellationToken)
    {
        var places = await PlacesAsync([.. entries.Select(row => row.WorkOrderId).Distinct()], cancellationToken);
        var users = entries.Select(row => row.UserId).Distinct().ToArray();
        var members = await context.Memberships.Where(row => users.Contains(row.UserId))
            .Select(row => new { row.UserId, row.Id }).ToDictionaryAsync(row => row.UserId, row => row.Id, cancellationToken);
        var memberIds = members.Values.ToArray();
        var held = await context.WorkforceProfiles.AsNoTracking().Where(row => memberIds.Contains(row.MembershipId))
            .ToDictionaryAsync(row => row.MembershipId, row => row.SkillIds, cancellationToken);
        var skills = await context.Skills.AsNoTracking().Where(row => row.IsActive).ToListAsync(cancellationToken);
        foreach (var entry in entries)
        {
            var place = places[entry.WorkOrderId];
            var day = TimeZoneInfo.FindSystemTimeZoneById(place.TimeZone).DayOf(entry.StartedAt);
            var member = members.TryGetValue(entry.UserId, out var id) ? id : (Guid?)null;
            var own = member is { } known ? held.GetValueOrDefault(known) ?? [] : [];
            var rate = RateBook.Find(
                rates, day, member,
                [.. skills.Where(row => own.Contains(row.Id) && row.WorkTypeIds.Contains(place.WorkTypeId))
                    .Select(row => row.Id)], place.FacilityId);
            if (rate is null || place.IsSample || entry.Minutes is not { } minutes)
            {
                continue;
            }

            context.Add(new CostEntry
            {
                Id = Guid.CreateVersion7(),
                TenantId = entry.TenantId,
                FacilityId = place.FacilityId,
                AssetId = place.AssetId,
                WorkOrderId = entry.WorkOrderId,
                DepartmentId = place.DepartmentId,
                Kind = CostKind.Labour,
                CostOn = day,
                Amount = PurchaseMoney.Round(rate.HourlyRate * minutes / MinutesPerHour),
                Currency = rate.Currency,
                Minutes = minutes,
                UnitPrice = rate.HourlyRate,
                TimeEntryId = entry.Id,
                RateId = rate.Id,
                CreatedAt = clock.GetUtcNow(),
            });
        }
    }

    /// <summary>The department that owns the asset pays, and for work without one the department that does the work.</summary>
    private async Task<Dictionary<Guid, Place>> PlacesAsync(Guid[] workOrderIds, CancellationToken cancellationToken) =>
        await (
            from work in context.WorkOrders
            where workOrderIds.Contains(work.Id)
            join facility in context.Facilities on work.FacilityId equals facility.Id
            select new Place(
                work.Id, work.FacilityId, facility.TimeZone, work.AssetId,
                context.Assets.Where(asset => asset.Id == work.AssetId).Select(asset => asset.DepartmentId).FirstOrDefault()
                    ?? work.DepartmentId,
                work.WorkTypeId, work.SampleSetId != null))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
}
