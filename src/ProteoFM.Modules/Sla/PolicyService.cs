using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Sla;

/// <param name="FacilityId">Empty for every facility that has no policy of its own.</param>
/// <param name="CalendarSeriesId">A calendar with a published version.</param>
/// <param name="Targets">At most one for each priority.</param>
/// <param name="PausingReasons">The reasons of a hold that stop the clock.</param>
public sealed record NewPolicyDraft(
    Guid? FacilityId, [property: JsonRequired] Guid CalendarSeriesId, IReadOnlyList<SlaTarget> Targets,
    IReadOnlyList<HoldReason> PausingReasons);

public sealed record PolicyDraftChange(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid CalendarSeriesId,
    IReadOnlyList<SlaTarget> Targets, IReadOnlyList<HoldReason> PausingReasons);

/// <param name="Id">This version of the policy.</param>
/// <param name="FacilityId">Empty for every facility that has no policy of its own.</param>
/// <param name="Number">Counts the versions from 1.</param>
/// <param name="CalendarSeriesId">The calendar, not a version of it.</param>
/// <param name="Targets">Working minutes for each priority.</param>
/// <param name="PausingReasons">The reasons of a hold that stop the clock.</param>
/// <param name="PublishedAt">Empty while this is a draft. A published version never changes.</param>
/// <param name="Version">Has to come back with the next change of the draft.</param>
public sealed record PolicyItem(
    Guid Id, Guid? FacilityId, int Number, Guid CalendarSeriesId, IReadOnlyList<SlaTarget> Targets,
    IReadOnlyList<HoldReason> PausingReasons, DateTimeOffset? PublishedAt, int Version);

/// <summary>Keeps what an organization promises about response and resolution.</summary>
public sealed class PolicyService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "sla_policy";
    private const int MostMinutes = 366 * 24 * 60;

    public Task<Page<PolicyItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageSla, async (_, token) =>
        {
            var rows = context.SlaPolicies.AsNoTracking();
            var found = await rows.OrderBy(row => row.FacilityId != null).ThenBy(row => row.FacilityId)
                .ThenByDescending(row => row.Number).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<PolicyItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PolicyItem> CreateAsync(
        ActiveSession active, NewPolicyDraft request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request.Targets, request.PausingReasons);
        return WriteAsync(active, key, collection, async token =>
        {
            if (request.FacilityId is { } facility
                && !await context.Facilities.AnyAsync(row => row.Id == facility && row.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("facilityId");
            }

            await RequireCalendarAsync(request.CalendarSeriesId, token);
            var last = await context.SlaPolicies.Where(row => row.FacilityId == request.FacilityId)
                .MaxAsync(row => (int?)row.Number, token) ?? 0;
            var policy = new SlaPolicy
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                Number = last + 1,
                CalendarSeriesId = request.CalendarSeriesId,
                Targets = Sorted(request.Targets),
                PausingReasons = Sorted(request.PausingReasons),
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(policy);
            events.Audit("sla_policy.drafted", Subject, policy.Id, active.UserId);
            return policy;
        }, cancellationToken);
    }

    public Task<PolicyItem> UpdateAsync(
        ActiveSession active, Guid id, PolicyDraftChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Validate(change.Targets, change.PausingReasons);
        return WriteAsync(active, key, collection, async token =>
        {
            var policy = await FindDraftAsync(id, change.Version, token);
            await RequireCalendarAsync(change.CalendarSeriesId, token);
            policy.CalendarSeriesId = change.CalendarSeriesId;
            policy.Targets = Sorted(change.Targets);
            policy.PausingReasons = Sorted(change.PausingReasons);
            policy.Version++;
            events.Audit("sla_policy.draft_changed", Subject, id, active.UserId);
            return policy;
        }, cancellationToken);
    }

    /// <summary>New work follows this version from now on. Work with a running clock keeps its own.</summary>
    public Task<PolicyItem> PublishAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, key, collection, async token =>
        {
            var policy = await FindDraftAsync(id, version, token);
            policy.PublishedAt = clock.GetUtcNow();
            policy.Version++;
            events.Audit("sla_policy.published", Subject, id, active.UserId);
            return policy;
        }, cancellationToken);
    }

    public Task DeleteAsync(ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageSla, async token =>
        {
            context.Remove(await FindDraftAsync(id, version, token));
            events.Audit("sla_policy.draft_deleted", Subject, id, active.UserId);
            await context.SaveOrRejectAsync("version.conflict", token);
            return true;
        }, cancellationToken);
    }

    private static PolicyItem Describe(SlaPolicy row) => new(
        row.Id, row.FacilityId, row.Number, row.CalendarSeriesId, row.Targets, row.PausingReasons, row.PublishedAt,
        row.Version);

    private static List<SlaTarget> Sorted(IEnumerable<SlaTarget> targets) => [.. targets.OrderBy(row => row.Priority)];

    private static List<HoldReason> Sorted(IEnumerable<HoldReason> reasons) => [.. reasons.Distinct().Order()];

    private static void Validate(IReadOnlyList<SlaTarget>? targets, IReadOnlyList<HoldReason>? pausingReasons)
    {
        var errors = new Dictionary<string, string[]>();
        if (targets is null || !targets.All(IsValid) || targets.DistinctBy(row => row.Priority).Count() != targets.Count)
        {
            errors["targets"] = ["sla_policy.wrong_targets"];
        }

        if (pausingReasons is null || !pausingReasons.All(Enum.IsDefined))
        {
            errors["pausingReasons"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>The response cannot be promised for later than the end of the work.</summary>
    private static bool IsValid(SlaTarget? row) => row is not null && Enum.IsDefined(row.Priority)
        && row.ResolutionMinutes is > 0 and <= MostMinutes
        && (row.ResponseMinutes is null || (row.ResponseMinutes > 0 && row.ResponseMinutes <= row.ResolutionMinutes));

    private Task<PolicyItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection, Func<CancellationToken, Task<SlaPolicy>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageSla, async token =>
        {
            await idempotency.EnterAsync(key, token);
            var policy = await change(token);
            idempotency.Complete(key, $"{collection}/{policy.Id}");
            await context.SaveOrRejectAsync("sla_policy.draft_exists", token);
            return Describe(policy);
        }, cancellationToken);

    private async Task RequireCalendarAsync(Guid seriesId, CancellationToken cancellationToken)
    {
        if (!await context.WorkCalendars.AnyAsync(
            row => row.SeriesId == seriesId && row.PublishedAt != null, cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("calendarSeriesId");
        }
    }

    private async Task<SlaPolicy> FindDraftAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        var policy = await context.SlaPolicies.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        if (policy.PublishedAt is not null)
        {
            throw new RejectedException(RejectionKind.Conflict, "sla_policy.published");
        }

        return policy.Version == version
            ? policy
            : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }
}
