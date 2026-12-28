using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.PersonalData;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Vendors;

/// <param name="ValidUntil">The access ends at this time by itself.</param>
/// <param name="JobIds">The jobs that the person works on. Empty only for somebody who sees nothing but orders.</param>
/// <param name="OpensOrders">Whether the person sees the purchase orders that were sent to the vendor, with their prices.</param>
public sealed record NewVendorAccess(
    [property: JsonRequired] string Email, [property: JsonRequired] DateTimeOffset ValidUntil,
    [property: JsonRequired] IReadOnlyList<Guid> JobIds, bool OpensOrders = false);

/// <param name="OpensOrders">Null leaves it as it is.</param>
public sealed record VendorAccessChange(
    [property: JsonRequired] DateTimeOffset ValidUntil, [property: JsonRequired] IReadOnlyList<Guid> JobIds,
    [property: JsonRequired] int Version, bool? OpensOrders = null);

public enum VendorAccessState
{
    /// <summary>The person has not accepted the invitation yet.</summary>
    Invited,
    Active,

    /// <summary>Ended by the organization or by its time. It can be opened again.</summary>
    Ended,
}

/// <param name="Name">The name of the person, once the invitation was accepted.</param>
public sealed record VendorAccessItem(
    Guid Id, string? Email, string? Name, VendorAccessState State, DateTimeOffset ValidUntil,
    IReadOnlyList<Guid> JobIds, bool OpensOrders, int Version);

/// <summary>
/// Decides which people of a vendor reach which jobs and until when. Each person has one membership that opens nothing but
/// the vendor portal (ADR-0063).
/// </summary>
public sealed class VendorAccessService(
    ProteoDbContext context, OrganizationAccess access, InvitationService invitations, MembershipEnd membershipEnd,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const int MostJobs = 200;
    private static readonly TimeSpan Longest = TimeSpan.FromDays(366);

    public Task<Page<VendorAccessItem>> ListAsync(
        ActiveSession active, Guid vendorId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewVendors, async (scope, token) =>
        {
            if (!await context.VendorsIn(scope).AnyAsync(row => row.Id == vendorId, token))
            {
                throw VendorRefusals.NotFound();
            }

            var rows = context.VendorAccesses.AsNoTracking().Where(row => row.VendorId == vendorId);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<VendorAccessItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<VendorAccessItem> InviteAsync(
        ActiveSession active, Guid vendorId, NewVendorAccess request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        Check(request.ValidUntil, request.JobIds, request.OpensOrders);
        var validUntil = request.ValidUntil.ToUniversalTime();
        return WriteAsync(active, vendorId, key, async (vendor, token) =>
        {
            RequireActive(vendor);
            await CheckJobsAsync(active, vendorId, accessId: null, request.JobIds, token);
            var invitation = await invitations.AddForVendorAsync(
                active, vendorId, request.Email, validUntil, token);
            var row = new VendorAccess
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                VendorId = vendorId,
                InvitationId = invitation.Id,
                ValidUntil = validUntil,
                OpensOrders = request.OpensOrders,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            AddJobs(row, request.JobIds);
            return await SaveAsync(
                active, row, "vendor.access_added", key, collection, InvitationService.PendingCode, token);
        }, cancellationToken);
    }

    /// <summary>
    /// Names a new end and the jobs. An access that ended opens again, as long as the person has not left for good.
    /// </summary>
    public Task<VendorAccessItem> ChangeAsync(
        ActiveSession active, Guid vendorId, Guid id, VendorAccessChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        Check(change.ValidUntil, change.JobIds, mayBeEmpty: true);
        return WriteAsync(active, vendorId, key, async (vendor, token) =>
        {
            RequireActive(vendor);
            var row = await LockAsync(vendorId, id, change.Version, token);
            var opensOrders = change.OpensOrders ?? row.OpensOrders;
            Check(change.ValidUntil, change.JobIds, opensOrders);
            var member = row.MembershipId is { } memberId
                ? await context.Memberships.SingleAsync(person => person.Id == memberId, token)
                : null;
            // Opening an access again gives its work away anew, so only a live one keeps what this member may not see.
            var isLive = row.EndedAt is null && row.ValidUntil > clock.GetUtcNow() && member is not { IsActive: false };
            await CheckJobsAsync(active, vendorId, isLive ? id : null, change.JobIds, token);
            if (member is not null)
            {
                await ReopenAsync(member, active.UserId, token);
            }
            else if (row.EndedAt is not null)
            {
                // The invitation was taken back, so its code opens nothing any more.
                throw new RejectedException(RejectionKind.Conflict, "vendor_access.ended");
            }

            await context.VendorAccessJobs.Where(link => link.AccessId == id).ExecuteDeleteAsync(token);
            AddJobs(row, change.JobIds);
            row.ValidUntil = change.ValidUntil.ToUniversalTime();
            row.OpensOrders = opensOrders;
            row.EndedAt = null;
            row.Version++;
            return await SaveAsync(
                active, row, "vendor.access_changed", key, collection, "version.conflict", token);
        }, cancellationToken);
    }

    /// <summary>
    /// Ends the access now. The sessions of the person go, and one that is in the middle of a request finds the access
    /// closed in the same transaction as its write.
    /// </summary>
    public Task<VendorAccessItem> EndAsync(
        ActiveSession active, Guid vendorId, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, vendorId, key, async (_, token) =>
        {
            var row = await LockAsync(vendorId, id, version, token);
            if (row.EndedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "vendor_access.ended");
            }

            row.EndedAt = clock.GetUtcNow();
            row.Version++;
            if (row.MembershipId is not { } memberId)
            {
                await invitations.RevokeForVendorAsync(row.InvitationId, active.UserId, token);
            }
            else if (await context.Memberships.SingleAsync(member => member.Id == memberId, token) is { IsActive: true } member)
            {
                await membershipEnd.EndAsync(member, "member.deactivated", active.UserId, token);
            }

            return await SaveAsync(active, row, "vendor.access_ended", key, collection, "version.conflict", token);
        }, cancellationToken);
    }

    /// <summary>Sends the invitation again, for as long as the access lasts and no longer than usual.</summary>
    public Task<VendorAccessItem> ResendAsync(
        ActiveSession active, Guid vendorId, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, vendorId, key, async (vendor, token) =>
        {
            RequireActive(vendor);
            var row = await LockAsync(vendorId, id, version, token);
            if (row.EndedAt is not null || row.ValidUntil <= clock.GetUtcNow())
            {
                throw new RejectedException(RejectionKind.Conflict, "vendor_access.ended");
            }

            await invitations.ResendForVendorAsync(active, row.InvitationId, row.ValidUntil, token);
            row.Version++;
            return await SaveAsync(active, row, "vendor.access_resent", key, collection, "version.conflict", token);
        }, cancellationToken);
    }

    private Task<VendorAccessItem> WriteAsync(
        ActiveSession active, Guid vendorId, WriteKey? key, Func<Vendor, CancellationToken, Task<VendorAccessItem>> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageVendors, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageVendors, token);
            return await change(await context.LockVendorAsync(scope, vendorId, token), token);
        }, cancellationToken);

    private async Task<VendorAccess> LockAsync(
        Guid vendorId, Guid id, int version, CancellationToken cancellationToken)
    {
        var row = await context.VendorAccesses
            .FromSql($"SELECT * FROM org.vendor_accesses WHERE id = {id} AND vendor_id = {vendorId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken) ?? throw VendorRefusals.NotFound();
        VendorRefusals.RequireVersion(row.Version, version);
        return row;
    }

    private async Task ReopenAsync(Membership member, Guid actorId, CancellationToken cancellationToken)
    {
        if (member.IsActive)
        {
            return;
        }

        if (await context.MemberProfiles.AnyAsync(
            row => row.UserId == member.UserId && (row.IsClosed || row.IsCleared), cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "member.cannot_reopen");
        }

        member.IsActive = true;
        member.Version++;
        events.Audit("member.activated", MembershipEnd.Subject, member.Id, actorId);
    }

    /// <summary>
    /// The jobs are open jobs of the vendor. A new one is of a type of work that the member may see (ADR-0054); one that
    /// a live access has already may stay.
    /// </summary>
    private async Task CheckJobsAsync(
        ActiveSession active, Guid vendorId, Guid? accessId, IReadOnlyList<Guid> jobIds,
        CancellationToken cancellationToken)
    {
        var ids = jobIds.ToArray();
        var ofTypes = context.WorkOrders.WithinTypes(context, active.UserId);
        if (await context.VendorJobs.CountAsync(
            row => ids.Contains(row.Id) && row.VendorId == vendorId && row.ClosedAt == null
                && (ofTypes.Any(work => work.Id == row.WorkOrderId)
                    || context.VendorAccessJobs.Any(link => link.AccessId == accessId && link.JobId == row.Id)),
            cancellationToken)
            != ids.Length)
        {
            throw FieldChecks.NotSupported("jobIds");
        }
    }

    private void AddJobs(VendorAccess row, IReadOnlyList<Guid> jobIds) =>
        context.AddRange(jobIds.Select(id => new VendorAccessJob
        {
            TenantId = row.TenantId,
            VendorId = row.VendorId,
            AccessId = row.Id,
            JobId = id,
        }));

    private async Task<VendorAccessItem> SaveAsync(
        ActiveSession active, VendorAccess row, string action, WriteKey? key, string collection, string conflict,
        CancellationToken cancellationToken)
    {
        events.Audit(action, Vendor.Subject, row.VendorId, active.UserId, new { accessId = row.Id });
        idempotency.Complete(key, $"{collection}/{row.Id}");
        await context.SaveOrRejectAsync(conflict, cancellationToken);
        return (await DescribeAsync([row], cancellationToken))[0];
    }

    private async Task<List<VendorAccessItem>> DescribeAsync(
        List<VendorAccess> rows, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var ids = rows.Select(row => row.Id).ToArray();
        var jobs = (await context.VendorAccessJobs.Where(link => ids.Contains(link.AccessId))
            .Select(link => new { link.AccessId, link.JobId }).ToListAsync(cancellationToken))
            .ToLookup(link => link.AccessId, link => link.JobId);
        var invitationIds = rows.Select(row => row.InvitationId).ToArray();
        var emails = await context.Invitations.Where(row => invitationIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Email, cancellationToken);
        var memberIds = rows.Select(row => row.MembershipId).OfType<Guid>().ToArray();
        var people = await context.Memberships.Where(row => memberIds.Contains(row.Id))
            .Select(row => new
            {
                row.Id,
                row.IsActive,
                Name = context.MemberProfiles.Where(profile => profile.UserId == row.UserId)
                    .Select(profile => profile.DisplayName).FirstOrDefault(),
            })
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var person = row.MembershipId is { } id ? people.GetValueOrDefault(id) : null;
                var state = row.EndedAt is not null || row.ValidUntil <= now || person is { IsActive: false }
                    ? VendorAccessState.Ended
                    : person is null ? VendorAccessState.Invited : VendorAccessState.Active;
                return new VendorAccessItem(
                    row.Id, emails.GetValueOrDefault(row.InvitationId), person?.Name, state, row.ValidUntil,
                    [.. jobs[row.Id].Order()], row.OpensOrders, row.Version);
            }),
        ];
    }

    private static void RequireActive(Vendor vendor)
    {
        if (!vendor.IsActive)
        {
            throw new RejectedException(RejectionKind.Conflict, "vendor.inactive");
        }
    }

    private void Check(DateTimeOffset validUntil, IReadOnlyList<Guid> jobIds, bool mayBeEmpty)
    {
        var errors = new Dictionary<string, string[]>();
        var now = clock.GetUtcNow();
        if (validUntil <= now || validUntil > now + Longest)
        {
            errors["validUntil"] = ["not_supported"];
        }

        if (jobIds is null || (jobIds.Count == 0 && !mayBeEmpty))
        {
            errors["jobIds"] = ["required"];
        }
        else if (jobIds.Count > MostJobs || jobIds.Distinct().Count() != jobIds.Count)
        {
            errors["jobIds"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }
}
