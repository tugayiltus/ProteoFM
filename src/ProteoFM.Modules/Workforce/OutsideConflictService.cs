using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Workforce;

/// <summary>What a planner needs to decide. It names neither the outside system nor its number for the person.</summary>
/// <param name="MembershipId">The person.</param>
/// <param name="State">Only for a period.</param>
/// <param name="StartsAt">Only for a period.</param>
/// <param name="EndsAt">Only for a period.</param>
/// <param name="SkillName">Only for the proof of a skill.</param>
/// <param name="ValidFrom">Only for the proof of a skill.</param>
/// <param name="ValidUntil">The last day of the proof. Empty: it does not end.</param>
/// <param name="IsWithdrawn">The proof was taken back.</param>
/// <param name="Version">Has to come back with the decision.</param>
public sealed record OutsideConflictItem(
    Guid Id, Guid MembershipId, string Name, OutsideConflictReason Conflict, OutsideReview Review, OutsideState? State,
    DateTimeOffset? StartsAt, DateTimeOffset? EndsAt, string? SkillName, DateOnly? ValidFrom, DateOnly? ValidUntil,
    bool IsWithdrawn, DateTimeOffset ReceivedAt, DateTimeOffset? DecidedAt, int Version);

/// <param name="IsAccepted">True lets the entry count. False leaves our own plan alone.</param>
public sealed record OutsideDecision(
    [property: JsonRequired] int Version, [property: JsonRequired] bool IsAccepted);

/// <summary>
/// The entries of outside systems that do not fit our plan. A planner of a site of the person decides. Neither answer
/// changes a shift, a leave or a proof of ours (ADR-0081).
/// </summary>
public sealed class OutsideConflictService(
    ProteoDbContext context, OrganizationAccess access, AssignmentRules assignments, BookingRules rules,
    LeavePlanners planners, PersonDirectory people, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    /// <param name="facilityId">Only people who work there.</param>
    /// <param name="review">Without it only what waits for a decision.</param>
    public Task<Page<OutsideConflictItem>> ListAsync(
        ActiveSession active, Guid? facilityId, OutsideReview? review, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var technicians = WorkforceService.TechniciansIn(context, scope);
            if (facilityId is { } site)
            {
                WorkforceService.RequireScope(scope, site);
                technicians = assignments.TechniciansOf(site, default);
            }

            var now = clock.GetUtcNow();
            var wanted = review ?? OutsideReview.Open;
            // What is over needs no decision any more.
            var periods = context.OutsideAvailabilities.AsNoTracking()
                .Where(row => row.Conflict != null && row.Review == wanted && row.EndsAt > now
                    && technicians.Any(member => member.Id == row.MembershipId))
                .Select(row => new { row.Id, row.ReceivedAt });
            var proofs = context.OutsideCertificates.AsNoTracking()
                .Where(row => row.Conflict != null && row.Review == wanted
                    && technicians.Any(member => member.Id == row.MembershipId))
                .Select(row => new { row.Id, row.ReceivedAt });
            var rows = periods.Concat(proofs);
            var ids = await rows.OrderBy(row => row.ReceivedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).Select(row => row.Id).ToListAsync(token);
            return new Page<OutsideConflictItem>(await DescribeAsync(ids, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>A planner can decide again, as long as the outside system sends nothing new.</summary>
    public Task<OutsideConflictItem> DecideAsync(
        ActiveSession active, Guid id, OutsideDecision decision, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(decision);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var technicians = WorkforceService.TechniciansIn(context, scope);
            OutsideEntry entry = await context.OutsideAvailabilities.SingleOrDefaultAsync(
                    row => row.Id == id && row.Conflict != null
                        && technicians.Any(member => member.Id == row.MembershipId), token) as OutsideEntry
                ?? await context.OutsideCertificates.SingleOrDefaultAsync(
                    row => row.Id == id && row.Conflict != null
                        && technicians.Any(member => member.Id == row.MembershipId), token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            // Neither a booking nor new content of the outside system comes in between.
            await rules.HoldPersonAsync(entry.MembershipId, token);
            await context.Entry(entry).ReloadAsync(token);
            if (context.Entry(entry).State is EntityState.Detached)
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            if (entry.Conflict is null || entry.Version != decision.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            await planners.RequireOtherAsync(active, entry.MembershipId, token);
            entry.Decide(decision.IsAccepted, active.UserId, clock.GetUtcNow());
            events.Audit(
                decision.IsAccepted ? "outside_entry.accepted" : "outside_entry.ignored",
                entry is OutsideCertificate ? OutsideCertificate.Subject : OutsideAvailability.Subject, id, active.UserId,
                new { entry.MembershipId });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync([id], token))[0];
        }, cancellationToken);
    }

    private async Task<IReadOnlyList<OutsideConflictItem>> DescribeAsync(
        List<Guid> ids, CancellationToken cancellationToken)
    {
        var periods = await context.OutsideAvailabilities.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToListAsync(cancellationToken);
        var proofs = await context.OutsideCertificates.AsNoTracking().Where(row => ids.Contains(row.Id))
            .ToListAsync(cancellationToken);
        var skillIds = proofs.Select(row => row.SkillId).Distinct().ToList();
        var skills = await context.Skills.AsNoTracking().Where(row => skillIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        OutsideEntry[] entries = [.. periods, .. proofs];
        var names = (await people.ReadAsync(
            [.. entries.Select(row => row.MembershipId).Distinct()], cancellationToken))
            .ToDictionary(row => row.Id, row => row.Name);
        var found = entries.ToDictionary(row => row.Id, row => ItemOf(row, names[row.MembershipId], skills));
        return ids.ConvertAll(id => found[id]);
    }

    private static OutsideConflictItem ItemOf(OutsideEntry entry, string name, Dictionary<Guid, string> skills)
    {
        var (period, proof) = (entry as OutsideAvailability, entry as OutsideCertificate);
        return new OutsideConflictItem(
            entry.Id, entry.MembershipId, name, entry.Conflict!.Value, entry.Review, period?.State, period?.StartsAt,
            period?.EndsAt, proof is null ? null : skills[proof.SkillId], proof?.ValidFrom, proof?.ValidUntil,
            proof?.IsWithdrawn ?? false, entry.ReceivedAt, entry.DecidedAt, entry.Version);
    }
}
