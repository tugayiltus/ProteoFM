using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="RecipientIds">One to ten members.</param>
public sealed record PdfRecipients(IReadOnlyList<Guid> RecipientIds);

/// <param name="SenderId">The account of the planner who sends it.</param>
/// <param name="RecipientId">The account of the member who gets it.</param>
internal sealed record PdfMailEvent(Guid WorkOrderId, Guid SenderId, Guid RecipientId);

/// <summary>Accepts a PDF for sending. Every recipient gets a message of their own, which can fail on its own.</summary>
public sealed class PdfMailService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, WorkOrderAccess workOrders,
    IdempotencyGuard idempotency, EventRecorder events)
{
    public const string RequestedEvent = "work_order.pdf_requested";
    private const int MostRecipients = 10;
    private const string RecipientsField = "recipientIds";

    /// <summary>Everybody who can get the PDF, by name: people with an address who see the work, also the planner.</summary>
    public Task<Page<PersonItem>> ListRecipientsAsync(
        ActiveSession active, Guid id, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await FindWorkAsync(grants, active, id, token);
            return await workOrders.ListAsync(
                WithAddress(workOrders.PeopleWith(work)), search, page, active.Language, token);
        }, cancellationToken);
    }

    public Task RequestAsync(
        ActiveSession active, Guid id, PdfRecipients recipients, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(recipients);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) =>
            {
                WorkOrderRefusals.RefuseSample(await FindWorkAsync(grants, active, id, token));
                await idempotency.EnterAsync(key, token);
                var members = (recipients.RecipientIds ?? []).Distinct().ToList();
                if (members.Count is 0 or > MostRecipients)
                {
                    throw Refuse("work_order.pdf_recipient_count");
                }

                foreach (var recipient in await FindAsync(members, id, token))
                {
                    events.Publish(
                        RequestedEvent, $"{Guid.CreateVersion7()}", new PdfMailEvent(id, active.UserId, recipient));
                }

                events.Audit(
                    "work_order.pdf_sent", WorkOrder.Subject, id, active.UserId, new { recipientIds = members });
                idempotency.Complete(key, location);
                await context.SaveChangesAsync(token);
                return true;
            },
            cancellationToken);
    }

    private static RejectedException Refuse(string code) => new(RejectionKind.Invalid, "validation.failed")
    {
        Errors = new Dictionary<string, string[]> { [RecipientsField] = [code] },
    };

    private IQueryable<Membership> WithAddress(IQueryable<Membership> members) =>
        members.Where(member => context.MemberProfiles.Any(
            profile => profile.UserId == member.UserId && profile.Email != null));

    /// <summary>The work, when this person sees it and plans work at its site.</summary>
    private async Task<WorkOrder> FindWorkAsync(
        IReadOnlyCollection<AccessGrant> grants, ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        var work = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        return AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId)
            ? work
            : throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
    }

    /// <summary>The accounts of the members, when each of them has an address and sees the work.</summary>
    private async Task<List<Guid>> FindAsync(List<Guid> members, Guid workOrderId, CancellationToken cancellationToken)
    {
        var users = await WithAddress(
                context.Memberships.Where(member => members.Contains(member.Id) && member.IsActive))
            .Select(member => member.UserId).ToListAsync(cancellationToken);
        var isComplete = users.Count == members.Count;
        foreach (var user in users)
        {
            isComplete = isComplete && await workOrders.CanSeeAsync(user, workOrderId, cancellationToken);
        }

        return isComplete ? users : throw Refuse("work_order.pdf_recipient_access");
    }
}
