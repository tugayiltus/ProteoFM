using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <param name="StartMinute">The minute of the day in the time zone of the site.</param>
/// <param name="EndMinute">An end that is not after the start lies on the next day.</param>
/// <param name="Weekdays">The days on which the shift starts: 1 is Monday and 7 is Sunday.</param>
public sealed record NewShift(
    Guid FacilityId, string Name, [property: JsonRequired] int StartMinute, [property: JsonRequired] int EndMinute,
    IReadOnlyList<int> Weekdays);

public sealed record ShiftChange(
    [property: JsonRequired] int Version, string Name, [property: JsonRequired] int StartMinute,
    [property: JsonRequired] int EndMinute, IReadOnlyList<int> Weekdays, [property: JsonRequired] bool IsActive);

public sealed record ShiftItem(
    Guid Id, Guid FacilityId, string Name, int StartMinute, int EndMinute, IReadOnlyList<int> Weekdays, bool IsActive,
    IReadOnlyList<PersonItem> Members, int Version);

/// <summary>Keeps the shifts of the sites and who works in them. A change does not move bookings that exist.</summary>
public sealed class ShiftService(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, PersonDirectory people,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const int MinutesOfDay = 24 * 60;
    private const int DaysOfWeek = 7;
    private const string Subject = "shift";

    public Task<Page<ShiftItem>> ListAsync(
        ActiveSession active, Guid? facilityId, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var rows = context.Shifts.AsNoTracking().Where(row =>
                (facilityId == null || row.FacilityId == facilityId) && (isActive == null || row.IsActive == isActive));
            if (scope.FacilityIds is { } visible)
            {
                rows = rows.Where(row => visible.Contains(row.FacilityId));
            }

            var found = await rows.OrderBy(row => row.StartMinute).ThenBy(row => row.Name).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ShiftItem>(
                await DescribeAsync(found, active.Language, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ShiftItem> CreateAsync(
        ActiveSession active, NewShift request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name, request.StartMinute, request.EndMinute, request.Weekdays);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await RequireFacilityAsync(context, scope, request.FacilityId, token);
            var shift = new Shift
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                Name = request.Name.Trim(),
                StartMinute = request.StartMinute,
                EndMinute = request.EndMinute,
                Weekdays = [.. request.Weekdays.Order()],
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(shift);
            events.Audit("shift.created", Subject, shift.Id, active.UserId);
            return await SaveAsync(active, shift, key, collection, token);
        }, cancellationToken);
    }

    public Task<ShiftItem> ChangeAsync(
        ActiveSession active, Guid id, ShiftChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name, change.StartMinute, change.EndMinute, change.Weekdays);
        return WriteAsync(active, id, change.Version, key, collection, (shift, _) =>
        {
            shift.Name = change.Name.Trim();
            shift.StartMinute = change.StartMinute;
            shift.EndMinute = change.EndMinute;
            shift.Weekdays = [.. change.Weekdays.Order()];
            shift.IsActive = change.IsActive;
            events.Audit("shift.updated", Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public Task<ShiftItem> SetMembersAsync(
        ActiveSession active, Guid id, MemberSelection selection, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var wanted = selection.MemberIds?.ToHashSet() ?? throw FieldChecks.NotSupported("memberIds");
        return WriteAsync(active, id, selection.Version, key, collection, async (shift, token) =>
        {
            var present = await context.ShiftMembers.Where(row => row.ShiftId == id).ToListAsync(token);
            var added = wanted.Except(present.Select(row => row.MembershipId)).ToArray();
            var removed = present.Where(row => !wanted.Contains(row.MembershipId)).ToArray();
            if (await assignments.TechniciansOf(shift.FacilityId).CountAsync(
                member => added.Contains(member.Id), token) != added.Length)
            {
                throw FieldChecks.NotSupported("memberIds");
            }

            context.RemoveRange(removed);
            context.AddRange(added.Select(member => new ShiftMember
            {
                TenantId = active.TenantId,
                ShiftId = id,
                MembershipId = member,
            }));
            events.Audit(
                "shift.members_changed", Subject, id, active.UserId,
                new { Added = added, Removed = removed.Select(row => row.MembershipId) });
        }, cancellationToken);
    }

    /// <summary>The site has to exist, to be real and to belong to the rights of the person.</summary>
    internal static async Task RequireFacilityAsync(
        ProteoDbContext context, AccessScope scope, Guid facilityId, CancellationToken cancellationToken)
    {
        if (!scope.Includes(facilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }

        var facility = await context.Facilities.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == facilityId, cancellationToken)
            ?? throw WorkOrderRefusals.WrongTarget("facilityId");
        if (facility.SampleSetId is not null)
        {
            throw WorkOrderRefusals.SampleNotAllowed();
        }
    }

    private static void Validate(string? name, int startMinute, int endMinute, IReadOnlyList<int>? weekdays)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        if (startMinute is < 0 or >= MinutesOfDay)
        {
            errors["startMinute"] = ["not_supported"];
        }

        if (endMinute is < 0 or >= MinutesOfDay)
        {
            errors["endMinute"] = ["not_supported"];
        }

        if (weekdays is null or { Count: 0 })
        {
            errors["weekdays"] = ["required"];
        }
        else if (weekdays.Any(day => day is < 1 or > DaysOfWeek) || weekdays.Distinct().Count() != weekdays.Count)
        {
            errors["weekdays"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private Task<ShiftItem> WriteAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        Func<Shift, CancellationToken, Task> change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var shift = await context.Shifts.SingleOrDefaultAsync(row => row.Id == id, token);
            if (shift is null || !scope.Includes(shift.FacilityId))
            {
                throw new RejectedException(RejectionKind.NotFound, "resource.not_found");
            }

            if (shift.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await change(shift, token);
            shift.Version++;
            return await SaveAsync(active, shift, key, collection, token);
        }, cancellationToken);
    }

    private async Task<ShiftItem> SaveAsync(
        ActiveSession active, Shift shift, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        idempotency.Complete(key, $"{collection}/{shift.Id}");
        await context.SaveOrRejectAsync("schedule.shift_name_taken", cancellationToken);
        return (await DescribeAsync([shift], active.Language, cancellationToken))[0];
    }

    private async Task<IReadOnlyList<ShiftItem>> DescribeAsync(
        List<Shift> rows, string language, CancellationToken cancellationToken)
    {
        var ids = rows.ConvertAll(row => row.Id);
        var members = await context.ShiftMembers.AsNoTracking().Where(row => ids.Contains(row.ShiftId))
            .ToListAsync(cancellationToken);
        var names = await people.ReadSortedAsync(
            [.. members.Select(row => row.MembershipId).Distinct()], language, cancellationToken);
        var shifts = members.ToLookup(row => row.ShiftId, row => row.MembershipId);
        return [.. rows.Select(row => new ShiftItem(
            row.Id, row.FacilityId, row.Name, row.StartMinute, row.EndMinute, row.Weekdays, row.IsActive,
            [.. names.Where(person => shifts[row.Id].Contains(person.Id))], row.Version))];
    }
}
