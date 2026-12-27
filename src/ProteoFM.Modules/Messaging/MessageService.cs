using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Messaging;

/// <param name="Text">At most 2,000 characters. It can be missing when there is a file.</param>
/// <param name="Mentions">The memberships of at most 20 other people of the conversation.</param>
/// <param name="FileIds">At most 10 files that the person has sent for a message before.</param>
/// <param name="WorkOrderId">Work that the person sees. The link gives nobody else access to it.</param>
public sealed record NewMessage(
    string? Text, IReadOnlyList<Guid>? Mentions = null, IReadOnlyList<Guid>? FileIds = null, Guid? WorkOrderId = null);

/// <summary>The work behind a link. Everything is null when the reader may not see it.</summary>
public sealed record MessageWork(Guid? Id, string? Number, string? Title);

/// <param name="AuthorName">Null when nobody of that name is known any more.</param>
/// <param name="Mentions">The names of the people it is meant for.</param>
/// <param name="Work">Null without a link.</param>
public sealed record MessageItem(
    Guid Id, long Sequence, string? AuthorName, bool IsOwn, string Text, IReadOnlyList<string> Mentions,
    bool MentionsReader, IReadOnlyList<FileItem> Files, MessageWork? Work, DateTimeOffset CreatedAt);

/// <summary>Messages in their order, the oldest first.</summary>
/// <param name="LastSequence">The number of the latest message of the conversation.</param>
/// <param name="HasMore">Whether there are more in the direction that was asked for.</param>
public sealed record MessagePage(IReadOnlyList<MessageItem> Items, long LastSequence, bool HasMore);

/// <summary>What part of a conversation is asked for: what follows a number, what stands before one, or the latest.</summary>
public sealed record MessageRange
{
    public const int DefaultLimit = 50;
    private const int LargestLimit = 100;

    public MessageRange(long? after, long? before, int? limit)
    {
        var errors = new Dictionary<string, string[]>();
        if (after < 0)
        {
            errors["after"] = ["not_supported"];
        }

        if (before < 1 || (before is not null && after is not null))
        {
            errors["before"] = ["not_supported"];
        }

        if (limit is < 1 or > LargestLimit)
        {
            errors["limit"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        (After, Before, Limit) = (after, before, limit ?? DefaultLimit);
    }

    public long? After { get; }

    public long? Before { get; }

    public int Limit { get; }
}

/// <summary>Writes and reads messages. The numbers inside a conversation have no gap, so nobody can miss one unnoticed.</summary>
public sealed class MessageService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader workOrders, PersonDirectory names,
    IdempotencyGuard idempotency, EventRecorder events, Notifier notifier, TimeProvider clock)
{
    private const int MostMentions = 20;
    internal const int MostFiles = 10;

    /// <summary>With a number to start after, exactly what the person has missed.</summary>
    public Task<MessagePage> ListAsync(
        ActiveSession active, Guid conversationId, MessageRange range, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(range);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var conversation = await context.FindConversationAsync(active.UserId, conversationId, token);
            var rows = context.ConversationMessages.AsNoTracking().Where(row => row.ConversationId == conversationId);
            var found = range.After is { } after
                ? await rows.Where(row => row.Sequence > after).OrderBy(row => row.Sequence)
                    .Take(range.Limit + 1).ToListAsync(token)
                : await rows.Where(row => range.Before == null || row.Sequence < range.Before)
                    .OrderByDescending(row => row.Sequence).Take(range.Limit + 1).ToListAsync(token);
            var hasMore = found.Count > range.Limit;
            List<ConversationMessage> page = [.. found.Take(range.Limit).OrderBy(row => row.Sequence)];
            return new MessagePage(
                await DescribeAsync(page, grants, active.UserId, token),
                Math.Max(conversation.LastSequence, page.Count > 0 ? page[^1].Sequence : 0), hasMore);
        }, cancellationToken);
    }

    /// <summary>
    /// Adds a message. The key is required: after a lost answer nobody knows whether the message arrived, and only the
    /// key keeps the repeat from being a second one.
    /// </summary>
    public Task<MessageItem> SendAsync(
        ActiveSession active, Guid conversationId, NewMessage message, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(message);
        if (key is null)
        {
            throw new RejectedException(RejectionKind.Invalid, "idempotency.key_invalid");
        }

        List<Guid> mentions = [.. (message.Mentions ?? []).Distinct()];
        List<Guid> fileIds = [.. (message.FileIds ?? []).Distinct()];
        Validate(message, mentions, fileIds);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.FindConversationAsync(active.UserId, conversationId, token);

            // One message after the other: the number is taken and used under this lock, so there is never a gap.
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM org.conversations WHERE id = {conversationId} FOR UPDATE", token);
            var conversation = await context.Conversations.SingleAsync(row => row.Id == conversationId, token);
            var members = await context.MembersOf(conversation)
                .Select(member => new { member.Id, member.UserId }).ToListAsync(token);
            if (!members.Exists(member => member.UserId == active.UserId))
            {
                // Whoever lost the conversation while waiting for the lock writes nothing into it.
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            if (conversation.Kind == ConversationKind.Direct && members.Count < 2)
            {
                throw new RejectedException(RejectionKind.Conflict, "conversation.person_gone");
            }

            var others = members.Where(member => member.UserId != active.UserId).ToList();
            if (!mentions.TrueForAll(id => others.Exists(member => member.Id == id)))
            {
                throw Wrong("mentions", "message.wrong_mention");
            }

            if (message.WorkOrderId is { } workId
                && !await workOrders.VisibleOrNone(grants, active.UserId).AnyAsync(row => row.Id == workId, token))
            {
                throw Wrong("workOrderId", "message.wrong_work");
            }

            var row = new ConversationMessage
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                ConversationId = conversationId,
                Sequence = conversation.LastSequence + 1,
                AuthorId = active.UserId,
                Text = message.Text?.Trim() ?? string.Empty,
                MentionedIds = mentions,
                WorkOrderId = message.WorkOrderId,
                CreatedAt = clock.GetUtcNow(),
            };
            conversation.LastSequence = row.Sequence;
            conversation.LastMessageAt = row.CreatedAt;
            context.Add(row);
            events.Audit(
                "message.sent", ConversationService.Subject, conversationId, active.UserId, new { messageId = row.Id });
            notifier.NotifyAboutMessage(
                conversationId, $"message:{row.Id}", active.UserId,
                [
                    .. others.Where(member => mentions.Contains(member.Id))
                        .Select(member => new NotificationTarget(member.UserId, NotificationKind.MessageMentioned)),
                    .. others.Select(member => new NotificationTarget(member.UserId, NotificationKind.MessageReceived)),
                ]);
            idempotency.Complete(key, $"{collection}?after={row.Sequence - 1}&limit=1");
            await context.SaveChangesAsync(token);

            // The files point to the message, so it is stored first.
            if (fileIds.Count > 0 && !await context.TieMessageFilesAsync(active.UserId, row.Id, fileIds, token))
            {
                throw Wrong("fileIds", "message.wrong_file");
            }

            await context.MarkReadAsync(active, conversationId, row.Sequence, token);
            return (await DescribeAsync([row], grants, active.UserId, token))[0];
        }, cancellationToken);
    }

    private static void Validate(NewMessage message, List<Guid> mentions, List<Guid> fileIds)
    {
        if (fileIds.Count == 0 || !string.IsNullOrWhiteSpace(message.Text))
        {
            var errors = new Dictionary<string, string[]>();
            errors.CheckText("text", message.Text, Lengths.Comment);
            RejectedException.ThrowIfAny(errors);
        }

        if (mentions.Count > MostMentions)
        {
            throw Wrong("mentions", "message.too_many_mentions");
        }

        if (fileIds.Count > MostFiles)
        {
            throw Wrong("fileIds", "message.too_many_files");
        }
    }

    private static RejectedException Wrong(string field, string code) => new(RejectionKind.Mismatch, code)
    {
        Errors = new Dictionary<string, string[]> { [field] = [code] },
    };

    private async Task<IReadOnlyList<MessageItem>> DescribeAsync(
        List<ConversationMessage> rows, IReadOnlyCollection<AccessGrant> grants, Guid userId,
        CancellationToken cancellationToken)
    {
        var authorIds = rows.Select(row => row.AuthorId).ToList();
        var authors = await context.MemberProfiles.Where(profile => authorIds.Contains(profile.UserId))
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);
        var mentioned = (await names.ReadAsync(
            [.. rows.SelectMany(row => row.MentionedIds).Distinct()], cancellationToken))
            .ToDictionary(person => person.Id, person => person.Name);
        var self = await context.Memberships.Where(member => member.UserId == userId).Select(member => member.Id)
            .ToListAsync(cancellationToken);
        var workIds = rows.Select(row => row.WorkOrderId).OfType<Guid>().ToList();
        var work = await workOrders.VisibleOrNone(grants, userId).AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => new MessageWork(row.Id, row.Number, row.Title), cancellationToken);
        var messageIds = rows.Select(row => row.Id).ToList();
        var links = await context.Files.Where(file => messageIds.Contains(file.MessageId!.Value))
            .Select(file => new { file.Id, file.MessageId }).ToListAsync(cancellationToken);
        var fileIds = links.ConvertAll(file => file.Id);
        var files = (await context.DescribeFiles(context.Files.Where(file => fileIds.Contains(file.Id)))
            .ToListAsync(cancellationToken)).OrderBy(file => file.CreatedAt).ThenBy(file => file.Id).ToList();
        return
        [
            .. rows.Select(row => new MessageItem(
                row.Id, row.Sequence, authors.GetValueOrDefault(row.AuthorId), row.AuthorId == userId, row.Text,
                [.. row.MentionedIds.Where(mentioned.ContainsKey).Select(person => mentioned[person])],
                row.MentionedIds.Exists(self.Contains),
                [.. files.Where(file => links.Exists(link => link.Id == file.Id && link.MessageId == row.Id))],
                row.WorkOrderId is { } id ? work.GetValueOrDefault(id, Hidden) : null, row.CreatedAt)),
        ];
    }

    private static readonly MessageWork Hidden = new(Id: null, Number: null, Title: null);
}
