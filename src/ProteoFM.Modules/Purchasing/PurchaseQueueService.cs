using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Purchasing;

/// <param name="CategoryIds">The categories of work whose shortages come to this queue. One queue per category and site.</param>
/// <param name="MemberIds">The memberships of the purchasers who buy for this queue.</param>
public sealed record NewPurchaseQueueContent(
    [property: JsonRequired] Guid FacilityId, [property: JsonRequired] PurchaseQueueKind Kind,
    [property: JsonRequired] string Name, [property: JsonRequired] IReadOnlyList<Guid> CategoryIds,
    [property: JsonRequired] IReadOnlyList<Guid> MemberIds);

public sealed record PurchaseQueueUpdate(
    [property: JsonRequired] PurchaseQueueKind Kind, [property: JsonRequired] string Name,
    [property: JsonRequired] IReadOnlyList<Guid> CategoryIds, [property: JsonRequired] IReadOnlyList<Guid> MemberIds,
    [property: JsonRequired] bool IsActive, [property: JsonRequired] int Version);

public sealed record PurchaseQueueItem(
    Guid Id, Guid FacilityId, PurchaseQueueKind Kind, string Name, bool IsActive, IReadOnlyList<Guid> CategoryIds,
    IReadOnlyList<Guid> MemberIds, bool IsMine, int Version);

/// <summary>Whoever approves orders at a site decides who buys for which work there.</summary>
public sealed class PurchaseQueueService(ProteoDbContext context, PurchaseGate gate, EventRecorder events)
{
    private const int MostEntries = 200;
    private static readonly List<Role> Purchasers = AccessRules.RolesWith(Permission.ManagePurchases);

    public Task<Page<PurchaseQueueItem>> ListAsync(
        ActiveSession active, Guid? facilityId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return gate.ReadAsync(active, async (view, token) =>
        {
            var (asksEverywhere, asks) = view.Of(Permission.RequestPurchases);
            var (approvesEverywhere, approves) = view.Of(Permission.ApprovePurchases);
            var rows = context.PurchaseQueues.AsNoTracking().Where(row =>
                (asksEverywhere || approvesEverywhere || asks.Contains(row.FacilityId) || approves.Contains(row.FacilityId))
                && (facilityId == null || row.FacilityId == facilityId));
            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<PurchaseQueueItem>(await DescribeAsync(found, view, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<PurchaseQueueItem> CreateAsync(
        ActiveSession active, NewPurchaseQueueContent queue, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(queue);
        Check(queue.Name, queue.CategoryIds, queue.MemberIds);
        return gate.WriteAsync<PurchaseQueueItem>(active, key, async (view, token) =>
        {
            RequireApprover(view, queue.FacilityId);
            var row = new PurchaseQueueRecord
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = queue.FacilityId,
                Kind = queue.Kind,
                Name = queue.Name.Trim(),
            };
            context.Add(row);
            await FillAsync(row, queue.CategoryIds, queue.MemberIds, token);
            events.Audit("purchase_queue.added", PurchaseQueueRecord.Subject, row.Id, active.UserId);
            return Done(row, view, $"{collection}/{row.Id}");
        }, cancellationToken);
    }

    public Task<PurchaseQueueItem> UpdateAsync(
        ActiveSession active, Guid id, PurchaseQueueUpdate queue, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(queue);
        Check(queue.Name, queue.CategoryIds, queue.MemberIds);
        return gate.WriteAsync<PurchaseQueueItem>(active, key, async (view, token) =>
        {
            var row = await context.PurchaseQueues.FromSql($"SELECT * FROM org.purchase_queues WHERE id = {id} FOR UPDATE")
                .SingleOrDefaultAsync(token);
            if (row is null || !(view.Has(Permission.RequestPurchases, row.FacilityId)
                || view.Has(Permission.ApprovePurchases, row.FacilityId)))
            {
                throw PurchaseRefusals.NotFound();
            }

            RequireApprover(view, row.FacilityId);
            PurchaseRefusals.RequireVersion(row.Version, queue.Version);
            await context.PurchaseQueueCategories.Where(link => link.QueueId == id).ExecuteDeleteAsync(token);
            await context.PurchaseQueueMembers.Where(link => link.QueueId == id).ExecuteDeleteAsync(token);
            row.Kind = queue.Kind;
            row.Name = queue.Name.Trim();
            row.IsActive = queue.IsActive;
            row.Version++;
            await FillAsync(row, queue.CategoryIds, queue.MemberIds, token);
            events.Audit("purchase_queue.changed", PurchaseQueueRecord.Subject, id, active.UserId);
            return Done(row, view, location);
        }, cancellationToken);
    }

    private PurchaseChange<PurchaseQueueItem> Done(PurchaseQueueRecord row, PurchaseView view, string location) => new(
        location, async token => (await DescribeAsync([row], view, token))[0], "purchase.queue_name_taken");

    private static void RequireApprover(PurchaseView view, Guid facilityId)
    {
        if (!view.Has(Permission.ApprovePurchases, facilityId))
        {
            throw PurchaseRefusals.Forbidden();
        }
    }

    private async Task FillAsync(
        PurchaseQueueRecord row, IReadOnlyList<Guid> categoryIds, IReadOnlyList<Guid> memberIds,
        CancellationToken cancellationToken)
    {
        var categories = categoryIds.ToArray();
        if (await context.RequestCategories.CountAsync(known => categories.Contains(known.Id), cancellationToken)
            != categories.Length)
        {
            throw FieldChecks.NotSupported("categoryIds");
        }

        if (await context.PurchaseQueueCategories.AnyAsync(
            link => link.FacilityId == row.FacilityId && categories.Contains(link.CategoryId), cancellationToken))
        {
            throw PurchaseRefusals.CategoryTaken();
        }

        var members = memberIds.ToArray();
        var purchasers = await context.Memberships.CountAsync(
            member => members.Contains(member.Id) && member.IsActive && member.VendorId == null && context.RoleAssignments.Any(
                role => role.MembershipId == member.Id && Purchasers.Contains(role.Role)
                    && (role.FacilityId == null || role.FacilityId == row.FacilityId)), cancellationToken);
        if (purchasers != members.Length)
        {
            throw FieldChecks.NotSupported("memberIds");
        }

        context.AddRange(categoryIds.Select(categoryId => new PurchaseQueueCategory
        {
            TenantId = row.TenantId,
            FacilityId = row.FacilityId,
            QueueId = row.Id,
            CategoryId = categoryId,
        }));
        context.AddRange(memberIds.Select(memberId => new PurchaseQueueMember
        {
            TenantId = row.TenantId,
            QueueId = row.Id,
            MembershipId = memberId,
        }));
    }

    private async Task<List<PurchaseQueueItem>> DescribeAsync(
        List<PurchaseQueueRecord> rows, PurchaseView view, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToArray();
        var categories = (await context.PurchaseQueueCategories.Where(link => ids.Contains(link.QueueId))
            .Select(link => new { link.QueueId, link.CategoryId }).ToListAsync(cancellationToken))
            .ToLookup(link => link.QueueId, link => link.CategoryId);
        var members = (await context.PurchaseQueueMembers.Where(link => ids.Contains(link.QueueId))
            .Select(link => new { link.QueueId, link.MembershipId }).ToListAsync(cancellationToken))
            .ToLookup(link => link.QueueId, link => link.MembershipId);
        var mine = await context.QueuesOf(view.UserId).Select(row => row.Id).ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(row => new PurchaseQueueItem(
                row.Id, row.FacilityId, row.Kind, row.Name, row.IsActive, [.. categories[row.Id].Order()],
                [.. members[row.Id].Order()], mine.Contains(row.Id), row.Version)),
        ];
    }

    private static void Check(string name, IReadOnlyList<Guid> categoryIds, IReadOnlyList<Guid> memberIds)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        CheckList("categoryIds", categoryIds);
        CheckList("memberIds", memberIds);
        RejectedException.ThrowIfAny(errors);

        void CheckList(string field, IReadOnlyList<Guid> ids)
        {
            if (ids is null)
            {
                errors[field] = ["required"];
            }
            else if (ids.Count > MostEntries || ids.Distinct().Count() != ids.Count)
            {
                errors[field] = ["not_supported"];
            }
        }
    }
}
