using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Purchasing;

namespace ProteoFM.Modules.Costs;

/// <summary>
/// What an hour costs from a day on. Exactly one of person, skill and site is given. Time that is counted already keeps its
/// amount, also when the first day lies in the past. Time that no rate fitted until now is counted at once.
/// </summary>
/// <param name="MembershipId">Needs the right in the whole organization, like a skill.</param>
public sealed record NewRate(
    [property: JsonRequired] decimal HourlyRate, [property: JsonRequired] string Currency,
    [property: JsonRequired] DateOnly StartsOn, Guid? MembershipId = null, Guid? SkillId = null, Guid? FacilityId = null);

/// <param name="Name">The person, the skill or the site.</param>
/// <param name="IsCurrent">The version that counts today for its owner.</param>
public sealed record RateItem(
    Guid Id, Guid? MembershipId, Guid? SkillId, Guid? FacilityId, string? Name, decimal HourlyRate, string Currency,
    DateOnly StartsOn, bool IsCurrent, DateTimeOffset CreatedAt);

/// <summary>Whoever keeps the costs of a site sets its rate. Rates of people and skills count at every site.</summary>
public sealed class RateService(
    ProteoDbContext context, OrganizationAccess access, CostRecorder costs, IdempotencyGuard idempotency,
    EventRecorder events, TimeProvider clock)
{
    private static readonly DateOnly FirstDay = new(1900, 1, 1);
    private static readonly DateOnly LastDay = new(2999, 12, 31);

    public Task<Page<RateItem>> ListAsync(ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageCosts, async (scope, token) =>
        {
            var rows = context.CostRates.ReadableIn(scope);
            return new Page<RateItem>(await ReadAsync(rows, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<RateItem> AddAsync(
        ActiveSession active, NewRate rate, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(rate);
        var errors = new Dictionary<string, string[]>();
        errors.CheckAmount("hourlyRate", rate.HourlyRate, StockRules.CostPlaces);
        errors.CheckCurrency("currency", rate.Currency);
        if (rate.StartsOn < FirstDay || rate.StartsOn > LastDay)
        {
            errors["startsOn"] = ["not_supported"];
        }

        if (new[] { rate.MembershipId, rate.SkillId, rate.FacilityId }.Count(id => id is not null) != 1)
        {
            errors["facilityId"] = ["cost.one_owner"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageCosts, token);
            await CheckOwnerAsync(rate, scope, token);
            var row = new RateVersion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MembershipId = rate.MembershipId,
                SkillId = rate.SkillId,
                FacilityId = rate.FacilityId,
                HourlyRate = rate.HourlyRate,
                Currency = rate.Currency,
                StartsOn = rate.StartsOn,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            await costs.CountOpenTimeAsync(row, token);
            events.Audit("cost_rate.added", RateVersion.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await ReadAsync(context.CostRates.Where(known => known.Id == row.Id), 0, 1, token))[0];
        }, cancellationToken);
    }

    private async Task CheckOwnerAsync(NewRate rate, AccessScope scope, CancellationToken cancellationToken)
    {
        if (rate.FacilityId is { } facilityId)
        {
            scope.Require(facilityId);
            if (!await context.Facilities.AnyAsync(row => row.Id == facilityId, cancellationToken))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            return;
        }

        if (!scope.IsWholeOrganization)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }

        if (rate.MembershipId is { } membershipId
            && !await context.Memberships.AnyAsync(row => row.Id == membershipId && row.VendorId == null, cancellationToken))
        {
            throw FieldChecks.NotSupported("membershipId");
        }

        if (rate.SkillId is { } skillId && !await context.Skills.AnyAsync(row => row.Id == skillId, cancellationToken))
        {
            throw FieldChecks.NotSupported("skillId");
        }
    }

    private async Task<List<RateItem>> ReadAsync(
        IQueryable<RateVersion> rows, int offset, int size, CancellationToken cancellationToken)
    {
        // The rate counts per site, and sites have different days. One day of the clock is close enough for a mark in a list.
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var found = await rows.OrderByDescending(row => row.StartsOn).ThenByDescending(row => row.CreatedAt)
            .ThenByDescending(row => row.Id).Skip(offset).Take(size)
            .Select(row => new
            {
                Rate = row,
                Person = context.Memberships.Where(member => member.Id == row.MembershipId)
                    .SelectMany(member => context.MemberProfiles.Where(profile => profile.UserId == member.UserId))
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
                Skill = context.Skills.Where(skill => skill.Id == row.SkillId).Select(skill => skill.Name).FirstOrDefault(),
                Site = context.Facilities.Where(site => site.Id == row.FacilityId).Select(site => site.Name).FirstOrDefault(),
                IsReplaced = context.CostRates.Any(other => other.MembershipId == row.MembershipId
                    && other.SkillId == row.SkillId && other.FacilityId == row.FacilityId && other.StartsOn <= today
                    && (other.StartsOn > row.StartsOn || (other.StartsOn == row.StartsOn && other.CreatedAt > row.CreatedAt))),
            }).AsNoTracking().ToListAsync(cancellationToken);
        return found.ConvertAll(row => new RateItem(
            row.Rate.Id, row.Rate.MembershipId, row.Rate.SkillId, row.Rate.FacilityId, row.Person ?? row.Skill ?? row.Site,
            row.Rate.HourlyRate, row.Rate.Currency, row.Rate.StartsOn, row.Rate.StartsOn <= today && !row.IsReplaced,
            row.Rate.CreatedAt));
    }
}

internal static class RateRules
{
    /// <summary>
    /// The rates that a person may read with this right to manage costs. A rate of a person or of a skill needs it in the whole
    /// organization. The lines of labour follow the same rule (<see cref="CostReader"/>).
    /// </summary>
    public static IQueryable<RateVersion> ReadableIn(this IQueryable<RateVersion> rates, AccessScope? scope)
    {
        var everywhere = scope?.IsWholeOrganization == true;
        var sites = (scope?.FacilityIds ?? []).ToArray();
        return rates.Where(row => everywhere || (row.FacilityId != null && sites.Contains(row.FacilityId.Value)));
    }
}
