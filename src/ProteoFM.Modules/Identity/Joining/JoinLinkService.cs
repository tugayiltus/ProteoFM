using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Joining;

public enum JoinLinkStatus
{
    Active,
    Expired,
    Full,
    Revoked,
}

public sealed record JoinLinkItem(
    Guid Id, Guid FacilityId, Role Role, JoinLinkStatus Status, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt,
    int Uses, int MaxUses, int Version);

/// <param name="FacilityId">The site that people ask for.</param>
/// <param name="Role">Only `Requester` or `Technician`.</param>
/// <param name="ValidDays">From 1 to 90.</param>
/// <param name="MaxUses">How many requests the link takes, from 1 to 1000.</param>
public sealed record NewJoinLink(Guid FacilityId, Role Role, int ValidDays, int MaxUses);

/// <param name="Link">The new link.</param>
/// <param name="Address">The address with the code. It cannot be read again later.</param>
/// <param name="QrCode">The address as an SVG image.</param>
public sealed record CreatedJoinLink(JoinLinkItem Link, string Address, string QrCode);

/// <param name="IsReached">Whether join links send no messages now, because the organization is new.</param>
public sealed record JoinMailLimit(bool IsReached);

/// <summary>Creates, lists and revokes the links through which people ask to join.</summary>
public sealed class JoinLinkService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    IOptions<MailOptions> options, EarlyMailLimit earlyMail, TimeProvider clock)
{
    internal const string NotFoundCode = "join.not_found";
    private const int MaxValidDays = 90;
    private const int MostUses = 1000;

    public Task<Page<JoinLinkItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (scope, token) =>
        {
            var rows = Visible(scope).AsNoTracking();
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<JoinLinkItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<JoinMailLimit> ReadMailLimitAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(
            active, Permission.AssignRoles,
            async (_, token) => new JoinMailLimit(!await earlyMail.HasRoomAsync(1, token)), cancellationToken);

    public Task<CreatedJoinLink> CreateAsync(
        ActiveSession active, NewJoinLink input, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.AssignRoles, token);
            var grant = new Grant(input.Role, input.FacilityId);
            if (!scope.Covers(grant))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            await access.RequireHeldAsync(active, [grant], token);
            if (!await context.HaveActiveFacilitiesAsync([grant], token))
            {
                throw FieldChecks.NotSupported("facilityId");
            }

            var code = LinkCode.Create();
            var now = clock.GetUtcNow();
            var link = new JoinLink
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = input.FacilityId,
                Role = input.Role,
                CodeHash = LinkCode.Hash(code),
                CreatedAt = now,
                ExpiresAt = now.AddDays(input.ValidDays),
                MaxUses = input.MaxUses,
            };
            context.Add(link);
            events.Audit("join_link.created", "join_link", link.Id, active.UserId, input);
            idempotency.Complete(key, $"{collection}/{link.Id}");
            await context.SaveChangesAsync(token);
            var address = options.Value.CreateLink("/join", $"code={code}");
            return new CreatedJoinLink(Describe(link), address, QrDrawing.ToSvg(address));
        }, cancellationToken);
    }

    /// <summary>Stops new requests. Requests that were filed before stay open for a decision.</summary>
    public Task<JoinLinkItem> RevokeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.AssignRoles, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.AssignRoles, token);
            var link = await Visible(scope).SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, NotFoundCode);
            if (link.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (link.RevokedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "join.closed");
            }

            link.RevokedAt = clock.GetUtcNow();
            link.Version++;
            events.Audit("join_link.revoked", "join_link", id, active.UserId);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveChangesAsync(token);
            return Describe(link);
        }, cancellationToken);
    }

    private static void Validate(NewJoinLink input)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Role is not (Role.Requester or Role.Technician))
        {
            errors["role"] = ["not_supported"];
        }

        if (input.ValidDays is < 1 or > MaxValidDays)
        {
            errors["validDays"] = ["not_supported"];
        }

        if (input.MaxUses is < 1 or > MostUses)
        {
            errors["maxUses"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>A poster gets dirty and torn, so the image can lose a quarter of its area.</summary>
    private IQueryable<JoinLink> Visible(AccessScope scope) => scope.FacilityIds is { } facilities
        ? context.JoinLinks.Where(row => facilities.Contains(row.FacilityId))
        : context.JoinLinks;

    private JoinLinkItem Describe(JoinLink link) => new(
        link.Id, link.FacilityId, link.Role, StatusOf(link), link.CreatedAt, link.ExpiresAt, link.Uses, link.MaxUses,
        link.Version);

    private JoinLinkStatus StatusOf(JoinLink link) => link switch
    {
        { RevokedAt: not null } => JoinLinkStatus.Revoked,
        _ when link.ExpiresAt <= clock.GetUtcNow() => JoinLinkStatus.Expired,
        _ when link.Uses >= link.MaxUses => JoinLinkStatus.Full,
        _ => JoinLinkStatus.Active,
    };
}
