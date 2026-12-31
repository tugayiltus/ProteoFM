using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldService;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity.Invitations;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Importing;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Identity.PersonalData;

/// <summary>
/// Clears the personal fields that one organization holds about a person. Work, evidence and the records of other
/// organizations stay. From then on the organization sees a neutral name instead of the person.
/// </summary>
public sealed class PersonalDataClearing(
    ProteoDbContext context, EventRecorder events, PhoneCodes phoneCodes, VisitCloser visitCloser,
    TimeProvider clock)
{
    private const int NeutralDigits = 8;

    /// <summary>
    /// Clears when the organization has approved it and the person no longer belongs to it. Otherwise nothing happens.
    /// The caller holds the organization, and has recorded the end of the membership in <paramref name="member"/>.
    /// </summary>
    internal async Task ClearIfDueAsync(Membership member, Guid actorId, CancellationToken cancellationToken)
    {
        if (member.IsActive || member.PersonalDataClearedAt is not null)
        {
            return;
        }

        // Before the save, or the query would not see a decision of this transaction. The end of the membership and
        // the decision have to be stored together anyway.
        await context.SaveChangesAsync(cancellationToken);
        var request = await context.PersonalDataRequests.SingleOrDefaultAsync(
            row => row.UserId == member.UserId && row.Kind == PersonalDataRequestKind.Deletion
                && row.Status == PersonalDataRequestStatus.Approved,
            cancellationToken);
        if (request is null)
        {
            return;
        }

        await ClearCopiesAsync(member, actorId, cancellationToken);
        var now = clock.GetUtcNow();
        member.PersonalDataClearedAt = now;
        member.Version++;
        request.ClearedAt = now;
        request.Version++;
        events.Audit("personal_data.cleared", PersonalDataRequestService.Subject, request.Id, actorId);
        await context.SaveChangesAsync(cancellationToken);
        await ClearClosedAccountAsync(member.UserId, cancellationToken);
    }

    /// <summary>
    /// Clears the account when its person has closed it and every organization has cleared its own part. The database
    /// checks both, because neither an administrator nor one organization can see the other memberships.
    /// </summary>
    internal Task ClearClosedAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT identity.clear_closed_account({userId})", cancellationToken);

    /// <summary>The same name as in the view of the members, for the copies that stand in other tables.</summary>
    internal static string NeutralName(Guid id) => $"#{id.ToString()[^NeutralDigits..]}";

    /// <summary>
    /// What stands in place of words about a person who was cleared, or null for everybody else. The caller holds
    /// a booking's work, which the clearing locks too, or the organization, which the clearing holds alone.
    /// </summary>
    internal static async Task<string?> FindNeutralWordsAsync(
        ProteoDbContext context, Guid membershipId, CancellationToken cancellationToken) =>
        await context.Memberships.AnyAsync(
            row => row.Id == membershipId && row.PersonalDataClearedAt != null, cancellationToken)
            ? NeutralName(membershipId)
            : null;

    private async Task ClearCopiesAsync(Membership member, Guid actorId, CancellationToken cancellationToken)
    {
        var neutral = NeutralName(member.Id);
        var (email, phone) = await context.MemberProfiles.Where(row => row.UserId == member.UserId)
            .Select(row => new ValueTuple<string?, string?>(row.Email, row.PhoneNumber)).SingleAsync(cancellationToken);
        var normalized = email?.ToUpperInvariant();
        var phones = await FindPhonesAsync(member.UserId, normalized, phone, cancellationToken);
        await phoneCodes.ForgetAsync(member.UserId, phones, cancellationToken);
        if (normalized is not null || phones.Count > 0)
        {
            // Several people can share a number, so an invitation that names another address is not of this person.
            var invitations = context.Invitations
                .Where(row => row.NormalizedEmail == null
                    ? phones.Contains(row.Phone!)
                    : row.NormalizedEmail == normalized);
            await invitations.Where(row => row.Status == InvitationStatus.Pending).ExecuteUpdateAsync(
                row => row.SetProperty(item => item.Status, InvitationStatus.Revoked)
                    .SetProperty(item => item.CodeHash, (byte[]?)null)
                    .SetProperty(item => item.PhoneCodeHash, (byte[]?)null),
                cancellationToken);
            await invitations.ExecuteUpdateAsync(
                row => row.SetProperty(item => item.Email, neutral).SetProperty(item => item.NormalizedEmail, neutral)
                    .SetProperty(item => item.Phone, (string?)null)
                    .SetProperty(item => item.Version, item => item.Version + 1),
                cancellationToken);

            // The person can also stand in the record of a vendor as the one to call. The company stays.
            var address = SearchPattern.Exactly(email ?? string.Empty);
            await context.Vendors.Where(row => EF.Functions.ILike(row.ContactEmail!, address, SearchPattern.Escape)
                    || phones.Contains(row.ContactPhone!))
                .ExecuteUpdateAsync(
                    row => row.SetProperty(item => item.ContactName, neutral)
                        .SetProperty(item => item.ContactEmail, (string?)null)
                        .SetProperty(item => item.ContactPhone, (string?)null)
                        .SetProperty(item => item.Version, item => item.Version + 1),
                    cancellationToken);
        }

        if (email is not null)
        {
            await ClearImportsAsync(email, cancellationToken);
        }

        await context.JoinRequests.Where(row => row.UserId == member.UserId).ExecuteUpdateAsync(
            row => row.SetProperty(item => item.Email, neutral).SetProperty(item => item.DisplayName, neutral)
                .SetProperty(item => item.Phone, (string?)null)
                .SetProperty(item => item.Version, item => item.Version + 1),
            cancellationToken);
        // The outcome stays, because the work was allowed with it. The measurement says where the person was.
        await context.PlaceChecks.Where(row => row.CheckedBy == member.UserId && row.MeasuredAt != null)
            .ExecuteUpdateAsync(
                row => row.SetProperty(item => item.MeasuredAt, (DateTimeOffset?)null)
                    .SetProperty(item => item.AccuracyMeters, (double?)null)
                    .SetProperty(item => item.DistanceMeters, (double?)null),
                cancellationToken);
        await context.ExternalIdentities.Where(row => row.UserId == member.UserId)
            .ExecuteDeleteAsync(cancellationToken);
        // When somebody works, is away and what they can do says nothing any more. The bookings stay with the work.
        await context.ShiftMembers.Where(row => row.MembershipId == member.Id).ExecuteDeleteAsync(cancellationToken);
        await context.ServiceZoneMembers.Where(row => row.MembershipId == member.Id)
            .ExecuteDeleteAsync(cancellationToken);
        await context.LeaveRequests.Where(row => row.MembershipId == member.Id).ExecuteDeleteAsync(cancellationToken);
        await context.Absences.Where(row => row.MembershipId == member.Id).ExecuteDeleteAsync(cancellationToken);
        foreach (var person in await context.OutsidePeople.AsNoTracking().Where(row => row.MembershipId == member.Id)
            .ToListAsync(cancellationToken))
        {
            await context.DeleteEntriesAsync(person, cancellationToken);
        }

        await context.OutsideAvailabilities.Where(row => row.MembershipId == member.Id)
            .ExecuteDeleteAsync(cancellationToken);
        await context.OutsideCertificates.Where(row => row.MembershipId == member.Id)
            .ExecuteDeleteAsync(cancellationToken);
        await context.OutsidePeople.Where(row => row.MembershipId == member.Id).ExecuteDeleteAsync(cancellationToken);
        await ClearQualificationsAsync(member.Id, cancellationToken);
        await context.WorkforceProfiles.Where(row => row.MembershipId == member.Id)
            .ExecuteDeleteAsync(cancellationToken);
        await visitCloser.CloseClearedAsync(member.Id, actorId, cancellationToken);
        await ClearFieldServiceAsync(member, phones, neutral, cancellationToken);
        await ClearSharedPositionsAsync(member.Id, cancellationToken);
        foreach (var own in await context.PersonalDataRequests
            .Where(row => row.UserId == member.UserId && row.Details != null).ToListAsync(cancellationToken))
        {
            own.Details = null;
        }

        // What was written stays with the conversation, like a comment with its work. What only describes the person goes.
        await context.ConversationReceipts.Where(row => row.UserId == member.UserId).ExecuteDeleteAsync(cancellationToken);
        await context.Presences.Where(row => row.UserId == member.UserId).ExecuteDeleteAsync(cancellationToken);
        await context.RemoveUnusedAnswersAsync(
            events,
            await context.UnsentMessageFilesOf(member.UserId).Select(row => row.Id).ToArrayAsync(cancellationToken),
            cancellationToken);

        // Photos that wait for a request nobody will send any more. Those of a sent request stay with it.
        await context.RemoveUnusedAnswersAsync(
            events,
            await context.UnusedAnswerFilesOf(member.UserId).Select(row => row.Id).ToArrayAsync(cancellationToken),
            cancellationToken);

        // The voice is the person. The words that the person confirmed stay in the description of the request.
        await context.RemoveTranscriptsAsync(
            events,
            await context.Transcripts.Where(row => row.CreatedBy == member.UserId).Select(row => row.Id)
                .ToArrayAsync(cancellationToken),
            withSent: true, cancellationToken);

        // An accepted explanation is a note about the source, like a comment. Everything else was only for the person.
        await context.AnalysisRuns.Where(row => row.CreatedBy == member.UserId).RemoveAsync(cancellationToken);
        await ClearTranslationsAsync(member.UserId, cancellationToken);
    }

    /// <summary>
    /// What the person wrote stays with the work. The copies in other languages can be made again, so they go for all work
    /// that the person had a part in, with every comment on it. The audit events keep whoever handed in an earlier round.
    /// Comes last, because the worker also holds the work before the translation.
    /// </summary>
    private async Task ClearTranslationsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var works = context.WorkOrders.Where(work => work.CreatedBy == userId || work.SubmittedBy == userId
            || context.Comments.Any(comment => comment.WorkOrderId == work.Id && comment.AuthorId == userId)
            || context.AuditEvents.Any(audit => audit.SubjectId == work.Id && audit.SubjectType == WorkOrder.Subject
                && audit.ActorUserId == userId)).Select(work => work.Id);
        await context.Translations.Where(row => works.Contains(row.SourceId) || context.Comments.Any(
                comment => comment.Id == row.SourceId && works.Contains(comment.WorkOrderId)))
            .ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The caller saves, so the documents go together with the records that name them.</summary>
    private async Task ClearQualificationsAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        var rows = await context.Qualifications.Where(row => row.MembershipId == membershipId)
            .ToListAsync(cancellationToken);
        var fileIds = rows.ConvertAll(row => row.FileId);
        var files = await context.Files.Where(row => fileIds.Contains(row.Id)).ToListAsync(cancellationToken);
        context.RemoveRange(rows);
        context.RemoveRange(files);
        files.ForEach(events.PublishRemoval);
    }

    /// <summary>
    /// Deletes where the person was and who looked at it. The looks of this person at others belong to those others. They
    /// stay until their time has passed, and show the neutral name.
    /// </summary>
    private async Task ClearSharedPositionsAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        var own = context.SharingSessions.Where(row => row.MembershipId == membershipId);
        await context.SharingPoints.Where(row => own.Any(session => session.Id == row.SessionId))
            .ExecuteDeleteAsync(cancellationToken);
        await context.SharingLooks.Where(row => own.Any(session => session.Id == row.SessionId))
            .ExecuteDeleteAsync(cancellationToken);
        await own.ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Takes the person out of the calls with one of their numbers, and deletes where they were. A shared number goes
    /// away for everybody, because nothing says which of them called.
    /// </summary>
    private async Task ClearFieldServiceAsync(
        Membership member, List<string> phones, string neutral, CancellationToken cancellationToken)
    {
        await context.ServiceCalls.Where(row => phones.Contains(row.CallerPhone!)).ExecuteUpdateAsync(
            row => row.SetProperty(item => item.CallerName, neutral)
                .SetProperty(item => item.CallerPhone, (string?)null),
            cancellationToken);
        var visits = context.Visits.Where(visit => context.Bookings.Any(
            booking => booking.Id == visit.BookingId && booking.MembershipId == member.Id));
        await context.VisitPositions.Where(row => visits.Any(visit => visit.Id == row.VisitId))
            .ExecuteDeleteAsync(cancellationToken);
        // A reason like an illness says something about the person. The words go, and that somebody wrote them stays.
        await visits.Where(row => row.CloseReason != null).ExecuteUpdateAsync(
            row => row.SetProperty(item => item.CloseReason, neutral), cancellationToken);
        await visits.Where(row => row.Note != null).ExecuteUpdateAsync(
            row => row.SetProperty(item => item.Note, neutral), cancellationToken);
        await context.ShiftHandovers.Where(row => row.FromMembershipId == member.Id || row.ToMembershipId == member.Id)
            .ExecuteUpdateAsync(
                row => row.SetProperty(item => item.Reason, neutral)
                    .SetProperty(item => item.Note, item => item.Note == null ? null : neutral),
                cancellationToken);
        await context.WorkSupportRequests.Where(row => row.MembershipId == member.Id).ExecuteUpdateAsync(
            row => row.SetProperty(item => item.Attempted, neutral).SetProperty(item => item.Need, neutral)
                .SetProperty(item => item.DecisionNote, item => item.DecisionNote == null ? null : neutral),
            cancellationToken);
        // The note of an approved handover speaks about the person who got the work, too. The rest is about the asker.
        await context.WorkSupportRequests.Where(row => row.ToMembershipId == member.Id && row.DecisionNote != null)
            .ExecuteUpdateAsync(row => row.SetProperty(item => item.DecisionNote, neutral), cancellationToken);
        await context.SecurityVisitors.Where(row => row.HostUserId == member.UserId).ExecuteUpdateAsync(
            row => row.SetProperty(item => item.HostUserId, (Guid?)null), cancellationToken);
        await context.SecurityHandovers
            .Where(row => (row.FromUserId == member.UserId || row.ToUserId == member.UserId) && row.Note != null)
            .ExecuteUpdateAsync(row => row.SetProperty(item => item.Note, neutral), cancellationToken);
    }

    /// <summary>
    /// The numbers that this organization holds of the person: the confirmed one of the account, and those of the
    /// invitations and of the requests to join.
    /// </summary>
    private async Task<List<string>> FindPhonesAsync(
        Guid userId, string? normalizedEmail, string? phone, CancellationToken cancellationToken)
    {
        var invited = await context.Invitations
            .Where(row => row.NormalizedEmail != null && row.NormalizedEmail == normalizedEmail)
            .Select(row => row.Phone).ToListAsync(cancellationToken);
        var requested = await context.JoinRequests.Where(row => row.UserId == userId)
            .Select(row => row.Phone).ToListAsync(cancellationToken);
        return [.. invited.Concat(requested).Append(phone).OfType<string>().Distinct()];
    }

    /// <summary>
    /// A file of people that waits for its confirmation holds their addresses. Without the row the preview is out of
    /// date, so somebody has to check the file again. The batches are locked first, as the worker and the import do.
    /// </summary>
    private Task<int> ClearImportsAsync(string email, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"""
            WITH open AS MATERIALIZED (
                SELECT id FROM org.import_batches
                WHERE tenant_id = platform.current_tenant_id() AND kind = {nameof(ImportKind.People)}
                    AND status = {nameof(ImportStatus.Ready)}
                ORDER BY id FOR UPDATE)
            UPDATE org.import_rows r SET data = '[]'
            WHERE r.tenant_id = platform.current_tenant_id() AND r.batch_id IN (SELECT id FROM open)
                AND EXISTS (SELECT 1 FROM jsonb_array_elements(r.data) cell
                    WHERE cell ->> 'field' = {ImportFields.Email} AND upper(cell ->> 'value') = upper({email}))
            """, cancellationToken);
}
