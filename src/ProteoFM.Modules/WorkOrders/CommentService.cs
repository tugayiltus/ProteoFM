using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="Text">At most 2,000 characters.</param>
/// <param name="Mentions">The memberships of at most 20 people who see the work.</param>
public sealed record NewComment(string Text, IReadOnlyList<Guid>? Mentions);

/// <summary>A comment. The name is null when the author is not a member any more.</summary>
/// <param name="Mentions">The names of the people it is meant for.</param>
public sealed record CommentItem(
    Guid Id, string? AuthorName, string Text, IReadOnlyList<string> Mentions, DateTimeOffset CreatedAt);

/// <summary>Reads and writes comments. Whoever sees the work can do both, whatever its state is.</summary>
public sealed class CommentService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, WorkOrderAccess people,
    PersonDirectory names, IdempotencyGuard idempotency, EventRecorder events, Notifier notifier, TimeProvider clock)
{
    private const int MostMentions = 20;

    /// <summary>The comments of a work order, the latest first.</summary>
    public Task<Page<CommentItem>> ListAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, id, token);
            var rows = context.Comments.AsNoTracking().Where(row => row.WorkOrderId == work.Id);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<CommentItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The other people who see the work, by name.</summary>
    public Task<Page<PersonItem>> ListCandidatesAsync(
        ActiveSession active, Guid id, string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, id, token);
            var rows = CandidatesFor(work, active.UserId).Join(
                context.MemberProfiles, member => member.UserId, profile => profile.UserId,
                (member, profile) => new { member.Id, profile.DisplayName });
            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = SearchPattern.Containing(search);
                rows = rows.Where(row => EF.Functions.ILike(row.DisplayName, pattern, SearchPattern.Escape));
            }

            var found = await rows.OrderBy(row => row.DisplayName).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size)
                .Select(row => new PersonItem(row.Id, row.DisplayName, true)).ToListAsync(token);
            return new Page<PersonItem>(found, await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<CommentItem> AddAsync(
        ActiveSession active, Guid id, NewComment comment, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(comment);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("text", comment.Text, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        List<Guid> mentions = [.. (comment.Mentions ?? []).Distinct()];
        if (mentions.Count > MostMentions)
        {
            throw WrongMentions("comment.too_many_mentions");
        }

        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var work = await reader.FindAsync(grants, active.UserId, id, token);
            var mentioned = await CandidatesFor(work, active.UserId).Where(member => mentions.Contains(member.Id))
                .Select(member => member.UserId).ToListAsync(token);
            if (mentioned.Count != mentions.Count)
            {
                throw WrongMentions("comment.wrong_mention");
            }

            var row = new WorkOrderComment
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                WorkOrderId = id,
                AuthorId = active.UserId,
                Text = comment.Text.Trim(),
                MentionedIds = mentions,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(row);
            events.Audit("work_order.commented", WorkOrder.Subject, id, active.UserId);
            notifier.Notify(
                work, $"commented:{row.Id}", active.UserId,
                [
                    .. mentioned.Select(user => new NotificationTarget(user, NotificationKind.Mentioned)),
                    .. (await ParticipantsOfAsync(work, token))
                        .Select(user => new NotificationTarget(user, NotificationKind.Commented)),
                ]);
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return (await DescribeAsync([row], token))[0];
        }, cancellationToken);
    }

    private static RejectedException WrongMentions(string code) => new(RejectionKind.Mismatch, code)
    {
        Errors = new Dictionary<string, string[]> { ["mentions"] = [code] },
    };

    private IQueryable<Membership> CandidatesFor(WorkOrder work, Guid userId) =>
        people.PeopleWith(work).Where(member => member.UserId != userId);

    /// <summary>The assigned person, the planner who entered the work and everybody who commented on it.</summary>
    private async Task<List<Guid>> ParticipantsOfAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        var users = await context.Comments.Where(row => row.WorkOrderId == work.Id)
            .Select(row => row.AuthorId).Distinct().ToListAsync(cancellationToken);
        users.AddRange(await notifier.AssigneeOfAsync(work, cancellationToken));
        if (!work.IsRequest)
        {
            users.Add(work.CreatedBy);
        }

        return users;
    }

    private async Task<IReadOnlyList<CommentItem>> DescribeAsync(
        List<WorkOrderComment> rows, CancellationToken cancellationToken)
    {
        var authorIds = rows.Select(row => row.AuthorId).ToList();
        var authors = await context.MemberProfiles.Where(profile => authorIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        var mentioned = (await names.ReadAsync(
            [.. rows.SelectMany(row => row.MentionedIds).Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        return
        [
            .. rows.Select(row => new CommentItem(
                row.Id, authors.GetValueOrDefault(row.AuthorId), row.Text,
                [.. row.MentionedIds.Where(mentioned.ContainsKey).Select(person => mentioned[person])], row.CreatedAt)),
        ];
    }
}
