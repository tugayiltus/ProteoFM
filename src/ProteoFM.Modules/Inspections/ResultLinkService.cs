using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Inspections;

/// <summary>Makes links to a result for people without an account, withdraws them and shows who used them.</summary>
public sealed class ResultLinkService(
    ProteoDbContext context, OrganizationAccess access, InspectionReader inspections, IdempotencyGuard idempotency,
    EventRecorder events, IOptions<MailOptions> options, TimeProvider clock)
{
    private const int MaxValidDays = 90;

    /// <summary>The newest first.</summary>
    public Task<Page<ResultLinkItem>> ListAsync(
        ActiveSession active, Guid inspectionId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await FindInspectionAsync(grants, active.UserId, inspectionId, token);
            var rows = context.ResultLinks.AsNoTracking().Where(row => row.InspectionId == inspectionId);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ResultLinkItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>Every use of one link, the latest first.</summary>
    public Task<Page<ResultLinkOpeningItem>> ListOpeningsAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var link = await FindLinkAsync(grants, active.UserId, id, token);
            var rows = context.ResultLinkOpenings.AsNoTracking().Where(row => row.LinkId == link.Id);
            var found = await rows.OrderByDescending(row => row.OpenedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).Select(row => new ResultLinkOpeningItem(row.Id, row.Kind, row.OpenedAt))
                .ToListAsync(token);
            return new Page<ResultLinkOpeningItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<CreatedResultLink> CreateAsync(
        ActiveSession active, Guid inspectionId, NewResultLink input, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var inspection = await FindInspectionAsync(grants, active.UserId, inspectionId, token);
            if (inspection.Status != InspectionStatus.HandedIn)
            {
                throw ResultLinkRefusals.NotHandedIn();
            }

            if (!await context.IsForOutsidersAsync(inspection, token))
            {
                throw ResultLinkRefusals.Sensitive();
            }

            var code = LinkCode.Create();
            var now = clock.GetUtcNow();
            var link = new ResultLink
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = inspection.FacilityId,
                InspectionId = inspectionId,
                RecipientName = input.RecipientName,
                RecipientEmail = input.RecipientEmail,
                CodeHash = LinkCode.Hash(code),
                CreatedBy = active.UserId,
                CreatedAt = now,
                ExpiresAt = now.AddDays(input.ValidDays),
            };
            context.Add(link);

            // The recipient is personal data. It stands in the link and not a second time in the trail.
            events.Audit(
                "result_link.created", ResultLink.Subject, link.Id, active.UserId, new { inspectionId, link.ExpiresAt });
            idempotency.Complete(key, $"{collection}/{link.Id}");
            await context.SaveChangesAsync(token);
            return new CreatedResultLink(
                (await DescribeAsync([link], token))[0], options.Value.CreateLink("/guest/results", $"code={code}"));
        }, cancellationToken);
    }

    /// <summary>Whoever opens the result holds the link meanwhile, so nobody reads it after the answer to this.</summary>
    public Task<ResultLinkItem> RevokeAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.Database.ExecuteSqlAsync($"SELECT 1 FROM org.result_links WHERE id = {id} FOR UPDATE", token);
            var link = await FindLinkAsync(grants, active.UserId, id, token);
            if (link.Version != version)
            {
                throw InspectionRefusals.Outdated();
            }

            if (link.RevokedAt is not null)
            {
                throw ResultLinkRefusals.Closed();
            }

            link.RevokedAt = clock.GetUtcNow();
            link.Version++;
            events.Audit("result_link.revoked", ResultLink.Subject, id, active.UserId);
            idempotency.Complete(key, $"{collection}/{id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync([link], token))[0];
        }, cancellationToken);
    }

    private static void Validate(NewResultLink input)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("recipientName", input.RecipientName, Lengths.Name);
        errors.CheckText("recipientEmail", input.RecipientEmail, Lengths.Email);
        if (!errors.ContainsKey("recipientEmail")
            && !(MailAddress.TryCreate(input.RecipientEmail, out var parsed) && parsed.Address == input.RecipientEmail))
        {
            errors["recipientEmail"] = ["not_supported"];
        }

        if (input.ValidDays is < 1 or > MaxValidDays)
        {
            errors["validDays"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>The inspection for a person who plans in its facility. Others who see it get a refusal.</summary>
    private async Task<Inspection> FindInspectionAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var row = await inspections.FindAsync(grants, userId, id, cancellationToken);
        return AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, row.FacilityId)
            ? row
            : throw InspectionRefusals.Forbidden();
    }

    private async Task<ResultLink> FindLinkAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var link = await context.ResultLinks.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw InspectionRefusals.NotFound();
        await FindInspectionAsync(grants, userId, link.InspectionId, cancellationToken);
        return link;
    }

    private async Task<IReadOnlyList<ResultLinkItem>> DescribeAsync(
        IReadOnlyList<ResultLink> links, CancellationToken cancellationToken)
    {
        var ids = links.Select(link => link.Id).ToList();
        var uses = await context.ResultLinkOpenings.Where(row => ids.Contains(row.LinkId)).GroupBy(row => row.LinkId)
            .Select(group => new { group.Key, Count = group.Count(), Last = group.Max(row => row.OpenedAt) })
            .ToDictionaryAsync(group => group.Key, cancellationToken);
        var authors = links.Select(link => link.CreatedBy).Distinct().ToList();
        var names = await context.MemberProfiles.Where(profile => authors.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        return
        [
            .. links.Select(link =>
            {
                var used = uses.GetValueOrDefault(link.Id);
                return new ResultLinkItem(
                    link.Id, link.InspectionId, link.RecipientName, link.RecipientEmail, StatusOf(link),
                    names.GetValueOrDefault(link.CreatedBy), link.CreatedAt, link.ExpiresAt, link.RevokedAt,
                    used?.Count ?? 0, used?.Last, link.Version);
            }),
        ];
    }

    private ResultLinkStatus StatusOf(ResultLink link) => link switch
    {
        { RevokedAt: not null } => ResultLinkStatus.Revoked,
        _ when link.ExpiresAt <= clock.GetUtcNow() => ResultLinkStatus.Expired,
        _ => ResultLinkStatus.Active,
    };
}
