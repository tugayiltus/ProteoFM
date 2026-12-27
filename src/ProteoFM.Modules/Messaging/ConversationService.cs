using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Messaging;

/// <summary>Opens the conversation with one person or that of a department. Exactly one of them is set.</summary>
/// <param name="PersonId">The membership of the other person.</param>
/// <param name="DepartmentId">A department of the person who opens it.</param>
public sealed record ConversationTarget(Guid? PersonId = null, Guid? DepartmentId = null);

/// <param name="Name">The name of the other person or of the department.</param>
/// <param name="PersonId">The membership of the other person in a direct conversation.</param>
/// <param name="CanWrite">False when the other person cannot read messages any more. The history stays.</param>
/// <param name="LastSequence">The number of the latest message, zero without one.</param>
/// <param name="ReadSequence">Up to which message the signed-in person has read.</param>
/// <param name="UnreadCount">The later messages of others.</param>
public sealed record ConversationItem(
    Guid Id, ConversationKind Kind, string Name, Guid? PersonId, Guid? DepartmentId, bool CanWrite, long LastSequence,
    DateTimeOffset? LastMessageAt, long ReadSequence, int UnreadCount, bool IsMuted);

/// <summary>A department whose conversation the signed-in person can open.</summary>
public sealed record MessagingDepartment(Guid Id, string Name);

public sealed record ReadMark(long Sequence);

public sealed record MuteChoice(bool IsMuted);

/// <summary>Opens and lists conversations, and keeps what each person has read and muted.</summary>
public sealed class ConversationService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderAccess people, EventRecorder events, TimeProvider clock)
{
    internal const string Subject = "conversation";

    /// <summary>
    /// The conversations of the person, the latest message first. A direct one appears with its first message. The search
    /// looks into the name of the other person or of the department, never into the messages.
    /// </summary>
    public Task<Page<ConversationItem>> ListAsync(
        ActiveSession active, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var self = await context.RequireMessagingAsync(active.UserId, token);
            var rows = context.ConversationsOf(active.UserId).AsNoTracking()
                .Where(row => row.LastSequence > 0 || row.Kind == ConversationKind.Department);
            if (!string.IsNullOrWhiteSpace(search))
            {
                rows = Named(rows, self, SearchPattern.Containing(search));
            }

            var found = await rows.OrderByDescending(row => row.LastMessageAt ?? row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<ConversationItem>(
                await DescribeAsync(found, active.UserId, self, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<ConversationItem> FindAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var self = await context.RequireMessagingAsync(active.UserId, token);
            var row = await context.FindConversationAsync(active.UserId, id, token);
            return (await DescribeAsync([row], active.UserId, self, token))[0];
        }, cancellationToken);
    }

    /// <summary>The other members to whom the person can write, by name.</summary>
    public Task<Page<PersonItem>> ListPeopleAsync(
        ActiveSession active, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.RequireMessagingAsync(active.UserId, token);
            return await people.ListAsync(
                context.MessagingMembers().Where(member => member.UserId != active.UserId), search, page, active.Language,
                token);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<MessagingDepartment>> ListDepartmentsAsync(
        ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync<IReadOnlyList<MessagingDepartment>>(active, async (_, token) =>
        {
            var self = await context.RequireMessagingAsync(active.UserId, token);
            return await DepartmentsOf(self).OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Select(row => new MessagingDepartment(row.Id, row.Name)).ToListAsync(token);
        }, cancellationToken);
    }

    /// <summary>Gives the conversation that exists, or makes it. Two calls at once get the same one.</summary>
    public Task<ConversationItem> OpenAsync(
        ActiveSession active, ConversationTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(target);
        if (target.PersonId is null == target.DepartmentId is null)
        {
            throw FieldChecks.NotSupported("personId");
        }

        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.HoldGrantsAsync(active, token);
            var self = await context.RequireMessagingAsync(active.UserId, token);
            var wanted = target.DepartmentId is { } departmentId
                ? await ForDepartmentAsync(active.TenantId, self, departmentId, token)
                : await ForPairAsync(active.TenantId, self, target.PersonId!.Value, token);
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({LockOf(wanted)}, 0))", token);
            var row = await context.Conversations.AsNoTracking().SingleOrDefaultAsync(
                other => other.DepartmentId == wanted.DepartmentId && other.FirstMembershipId == wanted.FirstMembershipId
                    && other.SecondMembershipId == wanted.SecondMembershipId, token);
            if (row is null)
            {
                row = wanted;
                context.Add(row);
                events.Audit("conversation.opened", Subject, row.Id, active.UserId);
                await context.SaveChangesAsync(token);
            }

            return (await DescribeAsync([row], active.UserId, self, token))[0];
        }, cancellationToken);
    }

    /// <summary>
    /// Says up to which message the person has read. A lower number than before changes nothing. With the latest message
    /// the notifications about the conversation are read too.
    /// </summary>
    public Task<bool> MarkReadAsync(
        ActiveSession active, Guid id, ReadMark mark, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(mark);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var row = await context.FindConversationAsync(active.UserId, id, token);
            if (mark.Sequence < 0 || mark.Sequence > row.LastSequence)
            {
                throw FieldChecks.NotSupported("sequence");
            }

            await context.MarkReadAsync(active, id, mark.Sequence, token);
            if (mark.Sequence == row.LastSequence)
            {
                var now = clock.GetUtcNow();
                await context.Notifications
                    .Where(item => item.UserId == active.UserId && item.ConversationId == id && item.ReadAt == null)
                    .ExecuteUpdateAsync(item => item.SetProperty(one => one.ReadAt, now), token);
            }

            return true;
        }, cancellationToken);
    }

    /// <summary>A muted conversation makes no notification at all. Its messages arrive as before.</summary>
    public Task<bool> MuteAsync(
        ActiveSession active, Guid id, MuteChoice choice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(choice);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await context.FindConversationAsync(active.UserId, id, token);
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO org.conversation_receipts (tenant_id, conversation_id, user_id, read_sequence, is_muted)
                VALUES ({active.TenantId}, {id}, {active.UserId}, 0, {choice.IsMuted})
                ON CONFLICT (tenant_id, conversation_id, user_id) DO UPDATE SET is_muted = excluded.is_muted
                """, token);
            return true;
        }, cancellationToken);
    }

    private IQueryable<Conversation> Named(IQueryable<Conversation> rows, Guid self, string pattern)
    {
        var people = context.Memberships.Where(member => member.Id != self).Join(
            context.MemberProfiles.Where(profile =>
                EF.Functions.ILike(profile.DisplayName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)),
            member => member.UserId, profile => profile.UserId, (member, _) => (Guid?)member.Id);
        var departments = context.Departments.Where(department =>
                EF.Functions.ILike(department.Name.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape))
            .Select(department => (Guid?)department.Id);
        return rows.Where(row => people.Contains(row.FirstMembershipId) || people.Contains(row.SecondMembershipId)
            || departments.Contains(row.DepartmentId));
    }

    private static string LockOf(Conversation row) =>
        $"conversation:{row.TenantId}:{row.DepartmentId}:{row.FirstMembershipId}:{row.SecondMembershipId}";

    private IQueryable<Department> DepartmentsOf(Guid membershipId) => context.Departments.AsNoTracking()
        .Where(row => row.IsActive && context.DepartmentMembers.Any(link =>
            link.DepartmentId == row.Id && link.MembershipId == membershipId));

    private async Task<Conversation> ForDepartmentAsync(
        Guid tenantId, Guid self, Guid departmentId, CancellationToken cancellationToken) =>
        await DepartmentsOf(self).AnyAsync(row => row.Id == departmentId, cancellationToken)
            ? new Conversation
            {
                Id = Guid.CreateVersion7(),
                TenantId = tenantId,
                Kind = ConversationKind.Department,
                DepartmentId = departmentId,
                CreatedAt = clock.GetUtcNow(),
            }
            : throw FieldChecks.NotSupported("departmentId");

    private async Task<Conversation> ForPairAsync(
        Guid tenantId, Guid self, Guid other, CancellationToken cancellationToken)
    {
        if (other == self
            || !await context.MessagingMembers().AnyAsync(member => member.Id == other, cancellationToken))
        {
            throw FieldChecks.NotSupported("personId");
        }

        var isFirst = self.CompareTo(other) < 0;
        return new Conversation
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Kind = ConversationKind.Direct,
            FirstMembershipId = isFirst ? self : other,
            SecondMembershipId = isFirst ? other : self,
            CreatedAt = clock.GetUtcNow(),
        };
    }

    private async Task<IReadOnlyList<ConversationItem>> DescribeAsync(
        List<Conversation> rows, Guid userId, Guid self, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToList();
        var others = rows.Select(row => OtherOf(row, self)).OfType<Guid>().ToList();
        var departmentIds = rows.Select(row => row.DepartmentId).ToList();
        var names = await context.Memberships.Where(member => others.Contains(member.Id))
            .Join(
                context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                (member, profile) => new { member.Id, profile.DisplayName })
            .ToDictionaryAsync(row => row.Id, row => row.DisplayName, cancellationToken);
        var writers = await context.MessagingMembers().Where(member => others.Contains(member.Id))
            .Select(member => member.Id).ToListAsync(cancellationToken);
        var departments = await context.Departments.Where(row => departmentIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var receipts = await context.ConversationReceipts.AsNoTracking()
            .Where(row => row.UserId == userId && ids.Contains(row.ConversationId))
            .ToDictionaryAsync(row => row.ConversationId, cancellationToken);
        var unread = await context.ConversationMessages
            .Where(row => ids.Contains(row.ConversationId) && row.AuthorId != userId
                && !context.ConversationReceipts.Any(receipt => receipt.ConversationId == row.ConversationId
                    && receipt.UserId == userId && receipt.ReadSequence >= row.Sequence))
            .GroupBy(row => row.ConversationId).Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Id, row => row.Count, cancellationToken);
        return
        [
            .. rows.Select(row =>
            {
                var other = OtherOf(row, self);
                var receipt = receipts.GetValueOrDefault(row.Id);
                return new ConversationItem(
                    row.Id, row.Kind, other is { } person ? names[person] : departments[row.DepartmentId!.Value], other,
                    row.DepartmentId, other is not { } reader || writers.Contains(reader), row.LastSequence,
                    row.LastMessageAt, receipt?.ReadSequence ?? 0, unread.GetValueOrDefault(row.Id),
                    receipt?.IsMuted ?? false);
            }),
        ];
    }

    private static Guid? OtherOf(Conversation row, Guid self) =>
        row.FirstMembershipId == self ? row.SecondMembershipId : row.FirstMembershipId;
}
