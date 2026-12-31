using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Security;

/// <summary>Signs visitors in and out. The times are the ones of the server.</summary>
public sealed class VisitorService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    SecurityPeople people, PlaceRules places, IOptions<SecurityOptions> options, TimeProvider clock)
{
    /// <summary>The latest arrival first.</summary>
    public Task<Page<VisitorItem>> ListAsync(
        ActiveSession active, VisitorFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageVisitors, async (scope, token) =>
        {
            var rows = Within(scope).AsNoTracking().Where(row =>
                (filter.FacilityId == null || row.FacilityId == filter.FacilityId)
                && (filter.IsPresent == null || (row.LeftAt == null) == filter.IsPresent));
            var found = await rows.OrderByDescending(row => row.ArrivedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<VisitorItem>(await ToItemsAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <param name="collection">The address of the visitors.</param>
    public Task<VisitorItem> ArriveAsync(
        ActiveSession active, NewVisitor request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", request.Name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            if (!(await context.HoldGrantsAsync(active, token)).Require(Permission.ManageVisitors).Includes(request.FacilityId))
            {
                throw SecurityRefusals.Wrong("facilityId");
            }

            await places.FindAsync(request.FacilityId, locationId: null, assetId: null, token);
            if (request.HostUserId is { } host && !await people.IsPresentAsync(host, request.FacilityId, token))
            {
                throw SecurityRefusals.Wrong("hostUserId");
            }

            var now = clock.GetUtcNow();
            var row = new SecurityVisitor
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                Name = request.Name.Trim(),
                HostUserId = request.HostUserId,
                ArrivedAt = now,
                RecordedBy = active.UserId,
                ClearAt = now.AddDays(options.Value.VisitorRetentionDays),
            };
            context.Add(row);
            events.Audit("visitor.arrived", SecurityVisitor.Subject, row.Id, active.UserId);
            idempotency.Complete(key, collection);
            await context.SaveChangesAsync(token);
            return (await ToItemsAsync([row], token)).Single();
        }, cancellationToken);
    }

    public Task<VisitorItem> LeaveAsync(
        ActiveSession active, Guid id, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = (await context.HoldGrantsAsync(active, token)).Require(Permission.ManageVisitors);
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM org.security_visitors WHERE id = {id} FOR UPDATE", token);
            var row = await Within(scope).SingleOrDefaultAsync(one => one.Id == id, token)
                ?? throw SecurityRefusals.NotFound();
            if (row.LeftAt is not null)
            {
                throw SecurityRefusals.VisitorLeft();
            }

            row.LeftAt = clock.GetUtcNow();
            events.Audit("visitor.left", SecurityVisitor.Subject, id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return (await ToItemsAsync([row], token)).Single();
        }, cancellationToken);
    }

    /// <summary>
    /// Deletes a visitor before the retention time is over, when the person asks for it. It takes the right that every other
    /// request about personal data takes. The audit log keeps that it happened, without the name.
    /// </summary>
    public Task<bool> DeleteAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManagePersonalData, async (scope, token) =>
        {
            if (await Within(scope).Where(row => row.Id == id).ExecuteDeleteAsync(token) == 0)
            {
                throw SecurityRefusals.NotFound();
            }

            events.Audit("visitor.deleted", SecurityVisitor.Subject, id, active.UserId);
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    private IQueryable<SecurityVisitor> Within(AccessScope scope)
    {
        var allowed = scope.FacilityIds;
        return context.SecurityVisitors.Where(row => allowed == null || allowed.Contains(row.FacilityId));
    }

    private async Task<List<VisitorItem>> ToItemsAsync(List<SecurityVisitor> rows, CancellationToken cancellationToken)
    {
        var facilityIds = rows.Select(row => row.FacilityId).Distinct().ToList();
        var facilities = await context.Facilities.Where(row => facilityIds.Contains(row.Id))
            .Select(row => new { row.Id, row.Name, row.TimeZone }).ToDictionaryAsync(row => row.Id, cancellationToken);
        var hostIds = rows.Select(row => row.HostUserId).OfType<Guid>().Distinct().ToList();
        var names = await context.MemberProfiles.Where(profile => hostIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        return rows.ConvertAll(row => new VisitorItem(
            row.Id, row.FacilityId, facilities[row.FacilityId].Name, facilities[row.FacilityId].TimeZone, row.Name,
            row.HostUserId is { } host ? names.GetValueOrDefault(host) : null, row.ArrivedAt, row.LeftAt, row.ClearAt));
    }
}
