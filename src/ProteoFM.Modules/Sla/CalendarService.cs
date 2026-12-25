using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Sla;

/// <param name="Name">What people call the calendar.</param>
/// <param name="TimeZone">An IANA name.</param>
/// <param name="Hours">The hours of the week, without overlaps.</param>
/// <param name="Holidays">Local days without working time.</param>
/// <param name="SeriesId">The calendar that gets a new version, or empty for a new calendar.</param>
public sealed record NewCalendarDraft(
    string Name, string TimeZone, IReadOnlyList<WorkingHours> Hours, IReadOnlyList<DateOnly> Holidays, Guid? SeriesId);

public sealed record CalendarDraftChange(
    [property: JsonRequired] int Version, string Name, string TimeZone, IReadOnlyList<WorkingHours> Hours,
    IReadOnlyList<DateOnly> Holidays);

/// <param name="Id">This version of the calendar.</param>
/// <param name="SeriesId">Shared by all versions of one calendar.</param>
/// <param name="Number">Counts the versions from 1.</param>
/// <param name="Name">What people call the calendar.</param>
/// <param name="TimeZone">An IANA name.</param>
/// <param name="Hours">The hours of the week.</param>
/// <param name="Holidays">Local days without working time.</param>
/// <param name="PublishedAt">Empty while this is a draft. A published version never changes.</param>
/// <param name="Version">Has to come back with the next change of the draft.</param>
public sealed record CalendarItem(
    Guid Id, Guid SeriesId, int Number, string Name, string TimeZone, IReadOnlyList<WorkingHours> Hours,
    IReadOnlyList<DateOnly> Holidays, DateTimeOffset? PublishedAt, int Version);

/// <summary>Keeps the hours in which an organization works.</summary>
public sealed class CalendarService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "calendar";
    private const int MostHours = 50;
    private const int MostHolidays = 400;
    private const int MinutesOfDay = 24 * 60;

    public Task<Page<CalendarItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageSla, async (_, token) =>
        {
            var rows = context.WorkCalendars.AsNoTracking();
            var found = await rows.OrderBy(row => row.SeriesId).ThenByDescending(row => row.Number)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<CalendarItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<CalendarItem> CreateAsync(
        ActiveSession active, NewCalendarDraft request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Name, request.TimeZone, request.Hours, request.Holidays);
        return WriteAsync(active, key, collection, async token =>
        {
            var id = Guid.CreateVersion7();
            var last = request.SeriesId is { } series
                ? await context.WorkCalendars.Where(row => row.SeriesId == series).MaxAsync(row => (int?)row.Number, token)
                    ?? throw new RejectedException(RejectionKind.NotFound, "not_found")
                : 0;
            var calendar = new WorkCalendar
            {
                Id = id,
                TenantId = active.TenantId,
                SeriesId = request.SeriesId ?? id,
                Number = last + 1,
                Name = request.Name.Trim(),
                TimeZone = request.TimeZone,
                Hours = Sorted(request.Hours),
                Holidays = Sorted(request.Holidays),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(calendar);
            events.Audit("calendar.drafted", Subject, id, active.UserId);
            return calendar;
        }, cancellationToken);
    }

    public Task<CalendarItem> UpdateAsync(
        ActiveSession active, Guid id, CalendarDraftChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Name, change.TimeZone, change.Hours, change.Holidays);
        return WriteAsync(active, key, collection, async token =>
        {
            var calendar = await FindDraftAsync(id, change.Version, token);
            calendar.Name = change.Name.Trim();
            calendar.TimeZone = change.TimeZone;
            calendar.Hours = Sorted(change.Hours);
            calendar.Holidays = Sorted(change.Holidays);
            calendar.Version++;
            events.Audit("calendar.draft_changed", Subject, id, active.UserId);
            return calendar;
        }, cancellationToken);
    }

    public Task<CalendarItem> PublishAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var calendar = await FindDraftAsync(id, version, token);
            calendar.PublishedAt = clock.GetUtcNow();
            calendar.Version++;
            events.Audit("calendar.published", Subject, id, active.UserId);
            return calendar;
        }, cancellationToken);
    }

    public Task DeleteAsync(ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageSla, async token =>
        {
            context.Remove(await FindDraftAsync(id, version, token));
            events.Audit("calendar.draft_deleted", Subject, id, active.UserId);
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }

    private static CalendarItem Describe(WorkCalendar row) => new(
        row.Id, row.SeriesId, row.Number, row.Name, row.TimeZone, row.Hours, row.Holidays, row.PublishedAt, row.Version);

    private static List<WorkingHours> Sorted(IEnumerable<WorkingHours> hours) =>
        [.. hours.OrderBy(row => row.Day).ThenBy(row => row.FromMinute)];

    private static List<DateOnly> Sorted(IEnumerable<DateOnly> holidays) => [.. holidays.Distinct().Order()];

    private static void Validate(
        string? name, string? timeZone, IReadOnlyList<WorkingHours>? hours, IReadOnlyList<DateOnly>? holidays)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        if (timeZone is null || !TimeZoneNames.IsSupported(timeZone))
        {
            errors["timeZone"] = ["not_supported"];
        }

        if (hours is not { Count: > 0 })
        {
            errors["hours"] = ["calendar.no_hours"];
        }
        else if (hours.Count > MostHours || !AreValid(Sorted(hours)))
        {
            errors["hours"] = ["calendar.wrong_hours"];
        }

        if (holidays is null || holidays.Count > MostHolidays)
        {
            errors["holidays"] = ["calendar.too_many_holidays"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static bool AreValid(List<WorkingHours> sorted) =>
        sorted.All(row => Enum.IsDefined(row.Day) && row.FromMinute >= 0 && row.FromMinute < row.ToMinute
            && row.ToMinute <= MinutesOfDay)
        && sorted.Zip(sorted.Skip(1)).All(pair =>
            pair.First.Day != pair.Second.Day || pair.First.ToMinute <= pair.Second.FromMinute);

    private Task<CalendarItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<WorkCalendar>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageSla, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var calendar = await change(token);
            idempotency.Complete(key, $"{collection}/{calendar.Id}");
            await context.SaveOrRejectAsync("calendar.draft_exists", token);
            return Describe(calendar);
        }, cancellationToken);

    private async Task<WorkCalendar> FindDraftAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var calendar = await context.WorkCalendars.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        if (calendar.PublishedAt is not null)
        {
            throw new RejectedException(RejectionKind.Conflict, "calendar.published");
        }

        return calendar.Version == version
            ? calendar
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
