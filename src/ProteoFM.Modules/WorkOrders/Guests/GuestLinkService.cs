using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders.Guests;

public enum GuestLinkStatus
{
    Active,
    Expired,
    Revoked,
}

/// <param name="Id">The link.</param>
/// <param name="FacilityId">The facility.</param>
/// <param name="LocationId">The place in it, or empty for the facility itself.</param>
/// <param name="Place">The names from the facility down to the place.</param>
/// <param name="Services">The chosen services with their newest titles. One that is closed meanwhile stays in the list.</param>
/// <param name="Status">Whether it takes requests.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="ExpiresAt">Its end, or empty for a printed label.</param>
/// <param name="Requests">How many requests came through it.</param>
/// <param name="Version">Has to come back with the revocation.</param>
public sealed record GuestLinkItem(
    Guid Id, Guid FacilityId, Guid? LocationId, IReadOnlyList<string> Place, IReadOnlyList<NamedReference> Services,
    GuestLinkStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, int Requests, int Version);

/// <param name="FacilityId">Where guests can ask for something.</param>
/// <param name="LocationId">A place in the facility. Without it the link stands for the facility.</param>
/// <param name="DefinitionIds">From 1 to 50 services that are open to guests in the facility.</param>
/// <param name="ValidDays">From 1 to 366. Without it the link is a printed label that works until somebody revokes it.</param>
public sealed record NewGuestLink(
    Guid FacilityId, Guid? LocationId, IReadOnlyList<Guid> DefinitionIds, int? ValidDays);

/// <param name="Link">The new link.</param>
/// <param name="Address">The address with the code. It cannot be read again later.</param>
/// <param name="QrCode">The address as an SVG image.</param>
public sealed record CreatedGuestLink(GuestLinkItem Link, string Address, string QrCode);

/// <summary>Opens places for people without an account, and closes them again.</summary>
public sealed class GuestLinkService(
    ProteoDbContext context, OrganizationAccess access, GuestServices services, RequestForms forms,
    LocationReader locations, IdempotencyGuard idempotency, EventRecorder events, IOptions<MailOptions> options,
    TimeProvider clock)
{
    internal const string Subject = "guest_link";
    private const int MaxValidDays = 366;
    private const int MostServices = 50;

    public Task<Page<GuestLinkItem>> ListAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageLocations, async (scope, token) =>
        {
            var rows = Visible(scope).AsNoTracking();
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<GuestLinkItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The services that can be chosen for a link in this facility.</summary>
    public Task<IReadOnlyList<NamedReference>> ListServicesAsync(
        ActiveSession active, Guid facilityId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync<IReadOnlyList<NamedReference>>(active, Permission.ManageLocations, async (scope, token) =>
        {
            RequireScope(scope, facilityId);
            return await forms.NewestOf(await services.OpenInAsync(facilityId, token))
                .OrderByText(row => row.Title, active.Language).ThenBy(row => row.Id)
                .Select(row => new NamedReference(row.DefinitionId, row.Title)).ToListAsync(token);
        }, cancellationToken);
    }

    public Task<CreatedGuestLink> CreateAsync(
        ActiveSession active, NewGuestLink input, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);
        return access.ExecuteAsync(active, Permission.ManageLocations, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageLocations, token);
            RequireScope(scope, input.FacilityId);
            await RequirePlaceAsync(input, token);
            var chosen = input.DefinitionIds.Distinct().ToList();
            var open = await services.OpenInAsync(input.FacilityId, token);
            if (await open.CountAsync(row => chosen.Contains(row.Id), token) != chosen.Count)
            {
                throw FieldChecks.NotSupported("definitionIds");
            }

            var code = LinkCode.Create();
            var now = clock.GetUtcNow();
            var link = new GuestLink
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = input.FacilityId,
                LocationId = input.LocationId,
                DefinitionIds = chosen,
                CodeHash = LinkCode.Hash(code),
                CreatedAt = now,
                ExpiresAt = input.ValidDays is { } days ? now.AddDays(days) : null,
            };
            context.Add(link);
            events.Audit("guest_link.created", Subject, link.Id, active.UserId, input);
            idempotency.Complete(key, $"{collection}/{link.Id}");
            await context.SaveChangesAsync(token);
            var address = options.Value.CreateLink("/guest/requests/new", $"code={code}");
            return new CreatedGuestLink((await DescribeAsync([link], token))[0], address, QrDrawing.ToSvg(address));
        }, cancellationToken);
    }

    /// <summary>Stops new requests. Those that were sent before go on, and their guests can still follow them.</summary>
    public Task<GuestLinkItem> RevokeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageLocations, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);

            // A guest sends under the same lock, so nothing comes in after the answer to this.
            var scope = await access.LockAsync(active, Permission.ManageLocations, token);
            var link = await Visible(scope).SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (link.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (link.RevokedAt is not null)
            {
                throw new RejectedException(RejectionKind.Conflict, "guest.closed");
            }

            link.RevokedAt = clock.GetUtcNow();
            link.Version++;
            events.Audit("guest_link.revoked", Subject, id, active.UserId);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveChangesAsync(token);
            return (await DescribeAsync([link], token))[0];
        }, cancellationToken);
    }

    private static void Validate(NewGuestLink input)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.DefinitionIds is not { Count: > 0 and <= MostServices })
        {
            errors["definitionIds"] = ["not_supported"];
        }

        if (input.ValidDays is < 1 or > MaxValidDays)
        {
            errors["validDays"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static void RequireScope(AccessScope scope, Guid facilityId)
    {
        if (!scope.Includes(facilityId))
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private async Task RequirePlaceAsync(NewGuestLink input, CancellationToken cancellationToken)
    {
        if (!await context.Facilities.AnyAsync(row => row.Id == input.FacilityId && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("facilityId");
        }

        if (input.LocationId is { } locationId && !await context.Locations.AnyAsync(
            row => row.Id == locationId && row.FacilityId == input.FacilityId && row.IsActive, cancellationToken))
        {
            throw FieldChecks.NotSupported("locationId");
        }
    }

    private IQueryable<GuestLink> Visible(AccessScope scope) => scope.FacilityIds is { } facilities
        ? context.GuestLinks.Where(row => facilities.Contains(row.FacilityId))
        : context.GuestLinks;

    private async Task<IReadOnlyList<GuestLinkItem>> DescribeAsync(
        IReadOnlyList<GuestLink> links, CancellationToken cancellationToken)
    {
        var paths = await locations.PathAsync([.. links.Select(PlaceOf).Distinct()], cancellationToken);
        var chosen = links.SelectMany(link => link.DefinitionIds).Distinct().ToList();
        var titles = await forms.NewestOf(context.RequestDefinitions.Where(row => chosen.Contains(row.Id)))
            .ToDictionaryAsync(row => row.DefinitionId, row => row.Title, cancellationToken);
        var ids = links.Select(link => link.Id).ToList();
        var counts = await context.GuestRequests.Where(row => ids.Contains(row.GuestLinkId))
            .GroupBy(row => row.GuestLinkId).Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        return
        [
            .. links.Select(link => new GuestLinkItem(
                link.Id, link.FacilityId, link.LocationId, [.. paths[PlaceOf(link)].Select(step => step.Name)],
                [.. link.DefinitionIds.Select(id => new NamedReference(id, titles[id]))], StatusOf(link),
                link.CreatedAt, link.ExpiresAt, counts.GetValueOrDefault(link.Id), link.Version)),
        ];
    }

    private static Guid PlaceOf(GuestLink link) => link.LocationId ?? link.FacilityId;

    private GuestLinkStatus StatusOf(GuestLink link) => link switch
    {
        { RevokedAt: not null } => GuestLinkStatus.Revoked,
        _ when link.ExpiresAt <= clock.GetUtcNow() => GuestLinkStatus.Expired,
        _ => GuestLinkStatus.Active,
    };
}
