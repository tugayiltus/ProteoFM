using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Security;

/// <summary>Records an incident, what the guards did about it, its evidence and the review of the supervisor.</summary>
public sealed class IncidentService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    IncidentReader reader, IncidentNotices notices, PlaceRules places, FileService files, Notifier notifier,
    TimeProvider clock)
{
    internal const int MostFiles = 50;

    /// <param name="collection">The address of the incidents.</param>
    public Task<IncidentDetails> CreateAsync(
        ActiveSession active, NewIncident request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("title", request.Title, Lengths.Name);
        errors.CheckText("description", request.Description, Lengths.Description);
        if (request.OccurredAt > now)
        {
            errors["occurredAt"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            if (!grants.Require(Permission.HandleIncidents).Includes(request.FacilityId))
            {
                throw SecurityRefusals.Wrong("facilityId");
            }

            var locationId = await places.FindAsync(request.FacilityId, request.LocationId, assetId: null, token);
            await context.ShareHandoverAsync(request.FacilityId, token);
            var row = new SecurityIncident
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                LocationId = locationId,
                Severity = request.Severity,
                State = IncidentState.Open,
                Title = request.Title.Trim(),
                Description = request.Description.Trim(),
                OccurredAt = request.OccurredAt?.ToUniversalTime() ?? now,
                ReportedBy = active.UserId,
                ReportedAt = now,
                HolderId = active.UserId,
                Version = 1,
            };
            context.Add(row);
            await notices.TellAsync(row, IncidentNoticeLevel.Guards, active.UserId, now, token);
            events.Audit("incident.recorded", SecurityIncident.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Writes down what somebody did. The first answer ends the chain of notices.</summary>
    public Task<IncidentDetails> RespondAsync(
        ActiveSession active, Guid id, IncidentAnswer answer, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        AnswerAsync(active, id, answer, IncidentEntryKind.Response, key, location, cancellationToken);

    /// <summary>Hands the incident to the supervisor.</summary>
    public Task<IncidentDetails> ResolveAsync(
        ActiveSession active, Guid id, IncidentAnswer answer, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        AnswerAsync(active, id, answer, IncidentEntryKind.Resolution, key, location, cancellationToken);

    /// <summary>Closes the incident, or gives it back to the guards.</summary>
    public Task<IncidentDetails> ReviewAsync(
        ActiveSession active, Guid id, IncidentReview review, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        var errors = new Dictionary<string, string[]>();
        if (review.IsAccepted)
        {
            errors.CheckOptionalText("text", review.Text, Lengths.Comment);
        }
        else
        {
            errors.CheckText("text", review.Text, Lengths.Comment);
        }

        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, key, location, async (row, grants, now, token) =>
        {
            if (!grants.Supervises(row.FacilityId))
            {
                throw SecurityRefusals.Forbidden();
            }

            if (row.State != IncidentState.Resolved)
            {
                throw SecurityRefusals.WrongState();
            }

            if (await reader.TookPartAsync(row, active.UserId, token))
            {
                throw SecurityRefusals.OwnReview();
            }

            if (row.Version != review.Version)
            {
                throw SecurityRefusals.Changed();
            }

            Note(
                row, review.IsAccepted ? IncidentEntryKind.Reviewed : IncidentEntryKind.SentBack, review.Text, active.UserId,
                now);
            if (review.IsAccepted)
            {
                row.State = IncidentState.Closed;
                row.ClosedAt = now;
            }
            else
            {
                row.State = IncidentState.Open;
                row.ResolvedAt = null;
                notifier.NotifyAboutIncident(
                    row.Id, $"incident_returned:{row.Id}:{row.Version}", active.UserId,
                    [new NotificationTarget(row.HolderId, NotificationKind.IncidentReturned)]);
            }

            events.Audit(
                review.IsAccepted ? "incident.closed" : "incident.sent_back", SecurityIncident.Subject, id, active.UserId);
        }, cancellationToken);
    }

    /// <summary>Adds a photo or a PDF as evidence. Only whoever may open the incident opens the file.</summary>
    public async Task<IncidentDetails> AddFileAsync(
        ActiveSession active, Guid id, Upload upload, WriteKey? key, string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);

        // Nobody makes the server read and decode a file that it would refuse anyway.
        await access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await CheckRoomAsync(await HoldAsync(await context.HoldGrantsAsync(active, token), id, token), token);
            return FileService.CheckType(upload, FilePurpose.Incident);
        }, cancellationToken);
        return await files.StoreAsync(
            active.TenantId, active.UserId, new FileService.FileOwner(FilePurpose.Incident), upload,
            (file, stored) => ChangeAsync(active, id, key, location, async (row, _, now, token) =>
            {
                await CheckRoomAsync(row, token);
                var piece = new SecurityIncidentFile
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = active.TenantId,
                    IncidentId = id,
                    FileId = file.Id,
                    CreatedBy = active.UserId,
                    CreatedAt = now,
                };
                context.Add(file);
                context.Add(piece);
                events.Audit(
                    "incident.file_added", SecurityIncident.Subject, id, active.UserId, new { evidenceId = piece.Id });
            }, stored), cancellationToken);
    }

    private Task<IncidentDetails> AnswerAsync(
        ActiveSession active, Guid id, IncidentAnswer answer, IncidentEntryKind kind, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("text", answer.Text, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        return ChangeAsync(active, id, key, location, (row, _, now, _) =>
        {
            if (row.State != IncidentState.Open)
            {
                throw SecurityRefusals.WrongState();
            }

            Note(row, kind, answer.Text, active.UserId, now);
            row.FirstResponseAt ??= now;
            row.NextNoticeAt = null;
            if (kind == IncidentEntryKind.Resolution)
            {
                row.State = IncidentState.Resolved;
                row.ResolvedAt = now;
            }

            events.Audit(
                kind == IncidentEntryKind.Resolution ? "incident.resolved" : "incident.answered", SecurityIncident.Subject,
                id, active.UserId);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    private Task<IncidentDetails> ChangeAsync(
        ActiveSession active, Guid id, WriteKey? key, string location,
        Func<SecurityIncident, List<AccessGrant>, DateTimeOffset, CancellationToken, Task> change,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            var row = await HoldAsync(grants, id, token);
            await change(row, grants, clock.GetUtcNow(), token);
            row.Version++;
            idempotency.Complete(key, location);
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    private async Task<SecurityIncident> HoldAsync(List<AccessGrant> grants, Guid id, CancellationToken cancellationToken)
    {
        var allowed = grants.Require(Permission.HandleIncidents).FacilityIds;
        await context.LockIncidentAsync(id, cancellationToken);
        return await context.SecurityIncidents.SingleOrDefaultAsync(
            row => row.Id == id && (allowed == null || allowed.Contains(row.FacilityId)), cancellationToken)
            ?? throw SecurityRefusals.NotFound();
    }

    private async Task CheckRoomAsync(SecurityIncident row, CancellationToken cancellationToken)
    {
        if (row.State == IncidentState.Closed)
        {
            throw SecurityRefusals.WrongState();
        }

        if (await context.SecurityIncidentFiles.CountAsync(piece => piece.IncidentId == row.Id, cancellationToken) >= MostFiles)
        {
            throw SecurityRefusals.TooManyFiles();
        }
    }

    private void Note(SecurityIncident row, IncidentEntryKind kind, string? text, Guid userId, DateTimeOffset now) =>
        context.Add(new SecurityIncidentEntry
        {
            Id = Guid.CreateVersion7(),
            TenantId = row.TenantId,
            IncidentId = row.Id,
            Kind = kind,
            Text = string.IsNullOrWhiteSpace(text) ? null : text.Trim(),
            CreatedBy = userId,
            CreatedAt = now,
        });
}
