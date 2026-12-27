using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Joining;

/// <param name="Phone">A number that the person has confirmed, or null.</param>
public sealed record JoinRequestItem(
    Guid Id, string Email, string DisplayName, Guid FacilityId, Role Role, JoinRequestStatus Status,
    DateTimeOffset CreatedAt, int Version, string? Phone);

/// <param name="Search">A part of the name or of the email address.</param>
/// <param name="Status">Only requests in this state.</param>
public sealed record JoinRequestFilter(string? Search, JoinRequestStatus? Status);

/// <summary>Asks the worker to tell the person about the approval.</summary>
public sealed record JoinApprovedEvent(Guid RequestId);

/// <summary>Shows who asks to join, and turns an approved request into a membership.</summary>
public sealed class JoinRequestService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    public const string ApprovedEvent = "join_request.approved";
    private const string Subject = "join_request";

    public Task<Page<JoinRequestItem>> ListAsync(
        ActiveSession active, JoinRequestFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (scope, token) =>
        {
            var rows = Visible(scope).AsNoTracking();
            if (filter.Status is { } status)
            {
                rows = rows.Where(row => row.Status == status);
            }

            if (!string.IsNullOrWhiteSpace(filter.Search))
            {
                var pattern = SearchPattern.Containing(filter.Search);
                rows = rows.Where(row => EF.Functions.ILike(row.Email.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                    || EF.Functions.ILike(row.DisplayName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<JoinRequestItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<JoinRequestItem> ApproveAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        DecideAsync(active, id, version, key, collection, async (request, token) =>
        {
            await AddMemberAsync(active, request, token);
            request.Status = JoinRequestStatus.Approved;
            events.Audit(ApprovedEvent, Subject, id, active.UserId, new { request.FacilityId, request.Role });
            events.Publish(ApprovedEvent, $"{id}", new JoinApprovedEvent(id));
        }, cancellationToken);

    public Task<JoinRequestItem> RejectAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        DecideAsync(active, id, version, key, collection, (request, _) =>
        {
            request.Status = JoinRequestStatus.Rejected;
            events.Audit("join_request.rejected", Subject, id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);

    private static JoinRequestItem Describe(JoinRequest row) => new(
        row.Id, row.Email, row.DisplayName, row.FacilityId, row.Role, row.Status, row.CreatedAt, row.Version,
        row.Phone);

    private Task<JoinRequestItem> DecideAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        Func<JoinRequest, CancellationToken, Task> decide, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.AssignRoles, token);
            var request = await Visible(scope).SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, JoinLinkService.NotFoundCode);
            if (request.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (request.Status != JoinRequestStatus.Pending)
            {
                throw new RejectedException(RejectionKind.Conflict, "join.closed");
            }

            await decide(request, token);
            request.Version++;
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveChangesAsync(token);
            return Describe(request);
        }, cancellationToken);
    }

    /// <summary>
    /// Saves the membership before the request changes: the database accepts a membership for another person only
    /// while a request of that person is open.
    /// </summary>
    private async Task AddMemberAsync(ActiveSession active, JoinRequest request, CancellationToken cancellationToken)
    {
        if (await context.Memberships.AnyAsync(row => row.UserId == request.UserId, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "join.already_member");
        }

        var grant = new Grant(request.Role, request.FacilityId);
        await access.RequireHeldAsync(active, [grant], cancellationToken);
        if (!await context.HaveActiveFacilitiesAsync([grant], cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "join.facility_inactive");
        }

        var now = clock.GetUtcNow();
        var member = new Membership
        {
            Id = Guid.CreateVersion7(),
            TenantId = request.TenantId,
            UserId = request.UserId,
            CreatedAt = now,
        };
        context.Add(member);
        context.Add(new RoleAssignment
        {
            Id = Guid.CreateVersion7(),
            TenantId = request.TenantId,
            MembershipId = member.Id,
            FacilityId = request.FacilityId,
            Role = request.Role,
            CreatedAt = now,
        });
        await context.SaveForOpenAccountAsync("join.closed", cancellationToken);
    }

    private IQueryable<JoinRequest> Visible(AccessScope scope) => scope.FacilityIds is { } facilities
        ? context.JoinRequests.Where(row => facilities.Contains(row.FacilityId))
        : context.JoinRequests;
}
