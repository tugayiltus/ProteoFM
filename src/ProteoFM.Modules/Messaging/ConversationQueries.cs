using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Messaging;

/// <summary>
/// The one place that says who takes part in a conversation. Every read, the live connection, the files and the
/// notifications ask here, so the end of a membership closes all of them together.
/// </summary>
internal static class ConversationQueries
{
    // Whoever only asks for something has the portal, and reaches the staff through the request.
    private static readonly List<Role> Writers = AccessRules.RolesWith(Permission.ViewWorkOrders);

    /// <summary>The active members who may use messages.</summary>
    public static IQueryable<Membership> MessagingMembers(this ProteoDbContext context) =>
        context.Memberships.Where(member => member.IsActive && context.RoleAssignments.Any(grant =>
            grant.MembershipId == member.Id && Writers.Contains(grant.Role)));

    /// <summary>The conversations in which this person takes part now.</summary>
    public static IQueryable<Conversation> ConversationsOf(this ProteoDbContext context, Guid userId)
    {
        var self = context.MessagingMembers().Where(member => member.UserId == userId);
        return context.Conversations.Where(row => self.Any(member =>
            member.Id == row.FirstMembershipId || member.Id == row.SecondMembershipId
            || (context.DepartmentMembers.Any(link => link.DepartmentId == row.DepartmentId && link.MembershipId == member.Id)
                && context.Departments.Any(department => department.Id == row.DepartmentId && department.IsActive))));
    }

    /// <summary>The people who take part in a conversation now.</summary>
    public static IQueryable<Membership> MembersOf(this ProteoDbContext context, Conversation conversation)
    {
        var (first, second, departmentId) =
            (conversation.FirstMembershipId, conversation.SecondMembershipId, conversation.DepartmentId);
        return context.MessagingMembers().Where(member =>
            member.Id == first || member.Id == second
            || (context.DepartmentMembers.Any(link => link.DepartmentId == departmentId && link.MembershipId == member.Id)
                && context.Departments.Any(department => department.Id == departmentId && department.IsActive)));
    }

    /// <summary>Finds a conversation of this person. One of others looks like one that does not exist.</summary>
    public static async Task<Conversation> FindConversationAsync(
        this ProteoDbContext context, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await context.ConversationsOf(userId).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw NotFound();

    /// <summary>The membership with which this person uses messages.</summary>
    public static async Task<Guid> RequireMessagingAsync(
        this ProteoDbContext context, Guid userId, CancellationToken cancellationToken) =>
        await context.MessagingMembers().Where(member => member.UserId == userId).Select(member => (Guid?)member.Id)
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");

    /// <summary>The files that this person has sent for a message that is not written yet.</summary>
    public static IQueryable<StoredFile> UnsentMessageFilesOf(this ProteoDbContext context, Guid userId) =>
        context.Files.Where(row => row.Purpose == FilePurpose.MessageDraft && row.CreatedBy == userId);

    /// <summary>Gives them to the message. False when one of them is not there any more.</summary>
    public static async Task<bool> TieMessageFilesAsync(
        this ProteoDbContext context, Guid userId, Guid messageId, IReadOnlyList<Guid> ids,
        CancellationToken cancellationToken) =>
        await context.UnsentMessageFilesOf(userId).Where(row => ids.Contains(row.Id)).ExecuteUpdateAsync(
            row => row.SetProperty(file => file.Purpose, FilePurpose.Message)
                .SetProperty(file => file.MessageId, messageId), cancellationToken) == ids.Count;

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");
}
