using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Assistance;

/// <param name="Minutes">Left out: the estimate.</param>
public sealed record SuggestionTime(
    [property: JsonRequired] Guid MembershipId, [property: JsonRequired] DateTimeOffset StartsAt, int? Minutes = null);

/// <param name="Assignment">Who gets the work. Without it only the department of the suggestion has it.</param>
/// <param name="Start">Books the work for a person. The calendar is checked at this moment.</param>
/// <param name="Proof">What the rules of the site ask for when work is made.</param>
public sealed record SuggestionConsent(
    [property: JsonRequired] int Version, Assignment? Assignment = null, SuggestionTime? Start = null,
    CreationProof? Proof = null);

public sealed record SuggestionRefusal(
    [property: JsonRequired] int Version, [property: JsonRequired] string Reason);

/// <summary>
/// The decision of a person. The work is made like any other work of a planner, so every rule for new work holds here too
/// (ADR-0080).
/// </summary>
public sealed class SuggestionApproval(
    ProteoDbContext context, OrganizationAccess access, SuggestionService suggestions, SuggestionReader reader,
    SuggestionAccess visibility, SuggestionSources sources, WorkOrderService works, BookingService bookings,
    BookingRules rules, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private static readonly string[] Required = ["required"];

    /// <summary>Makes the one work of this suggestion, or leads to the work that there is for the same matter.</summary>
    public async Task<SuggestionItem> ApproveAsync(
        ActiveSession active, Guid id, SuggestionConsent consent, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(consent);
        if (consent.Start is not null && consent.Assignment?.AssigneeId is not null)
        {
            // The booking gives the work to its person.
            throw FieldChecks.NotSupported("assignment.assigneeId");
        }

        if (await PrepareAsync(active, id, consent, key, collection, cancellationToken) is { } plan)
        {
            try
            {
                await MakeAsync(active, id, consent, plan, key, collection, cancellationToken);
            }
            catch (RejectedException error) when (error.Code == SuggestionService.WorkExistsCode)
            {
                // Somebody made the work between the two steps, so this approval leads there.
                context.ChangeTracker.Clear();
                if (await PrepareAsync(active, id, consent, key, collection, cancellationToken) is not null)
                {
                    throw;
                }
            }
        }

        context.ChangeTracker.Clear();
        return await reader.ReadAsync(active, id, cancellationToken);
    }

    /// <summary>Ends the suggestion without work.</summary>
    public Task<SuggestionItem> RejectAsync(
        ActiveSession active, Guid id, SuggestionRefusal refusal, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(refusal);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", refusal.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var (row, grants) = await HoldAsync(active, id, refusal.Version, token);
            Decide(row, active.UserId, workOrderId: null, isExisting: false, refusal.Reason.Trim());
            events.Audit("suggestion.rejected", Suggestion.Subject, row.Id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Checks the suggestion, or ends it at the work that is there already.</summary>
    /// <returns>What to make, or null when the decision is made.</returns>
    private Task<Plan?> PrepareAsync(
        ActiveSession active, Guid id, SuggestionConsent consent, WriteKey? key, string collection,
        CancellationToken cancellationToken) => access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var (row, grants) = await HoldAsync(active, id, consent.Version, token);
            if (await FindWorkAsync(row, token) is { } workId)
            {
                if (await visibility.FindWorkAsync(grants, active.UserId, workId, token) is null)
                {
                    throw SuggestionService.WorkExists();
                }

                var shown = await reader.ViewAsync(row, token);
                Approve(row, shown.Fields, active.UserId, workId, isExisting: true);
                idempotency.Complete(key, $"{collection}/{workId}");
                await context.SaveOrRejectAsync("version.conflict", token);
                return null;
            }

            await RequireCurrentAsync(row, token);
            var view = await reader.ViewAsync(row, token);
            if (view.NeedsChoice)
            {
                throw new RejectedException(RejectionKind.Conflict, "suggestion.choice_needed");
            }

            return new Plan(OrderOf(row, view, consent), view.Fields);
        }, cancellationToken);

    private async Task MakeAsync(
        ActiveSession active, Guid id, SuggestionConsent consent, Plan plan, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        context.ChangeTracker.Clear();
        Suggestion row = null!;
        await works.CreateAsync(
            active, plan.Order, key, collection,
            async (work, token) =>
            {
                // The booking and the source name the work, so it has to be there first.
                await context.SaveChangesAsync(token);
                if (consent.Start is { } start)
                {
                    await bookings.PlaceAsync(
                        work, new NewBooking(work.Id, work.Version, start.MembershipId, start.StartsAt, start.Minutes),
                        active.UserId, token);
                }

                await sources.TieAsync(row, work.Id, active.UserId, token);
                Approve(row, plan.Fields, active.UserId, work.Id, isExisting: false);
            },
            cancellationToken,
            async token =>
            {
                (row, _) = await HoldAsync(active, id, consent.Version, token);
                if (await FindWorkAsync(row, token) is not null)
                {
                    throw SuggestionService.WorkExists();
                }

                await RequireCurrentAsync(row, token);
                await sources.RequireReadyAsync(row, token);
                if (consent.Start is { } start)
                {
                    await rules.HoldPersonAsync(start.MembershipId, token);
                }
            });
    }

    /// <summary>
    /// Reads the rights of this moment, holds the source and then the suggestion. Whoever comes second sees what the first
    /// one did.
    /// </summary>
    private async Task<(Suggestion Row, IReadOnlyCollection<AccessGrant> Grants)> HoldAsync(
        ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        var grants = await context.HoldGrantsAsync(active, cancellationToken);
        var seen = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        await sources.HoldAsync(seen, cancellationToken);
        return (await suggestions.HoldAsync(id, version, cancellationToken), grants);
    }

    private Task<Guid?> FindWorkAsync(Suggestion row, CancellationToken cancellationToken) =>
        sources.FindWorkAsync(row.TranscriptId, row.FindingId, row.AlarmId, cancellationToken);

    private async Task RequireCurrentAsync(Suggestion row, CancellationToken cancellationToken)
    {
        if (!await sources.IsCurrentAsync(row, cancellationToken))
        {
            throw new RejectedException(RejectionKind.Conflict, "suggestion.source_changed");
        }
    }

    private static NewWorkOrder OrderOf(Suggestion row, SuggestionView view, SuggestionConsent consent)
    {
        var fields = view.Fields;
        var errors = view.Missing.ToDictionary(name => name, _ => Required);
        var description = SuggestionFields.DescriptionOf(
            fields.ValueOf(SuggestionFields.Summary), fields.ValueOf(SuggestionFields.Steps));
        if (description.Length > Lengths.Description)
        {
            errors[SuggestionFields.Steps] = ["too_long"];
        }

        RejectedException.ThrowIfAny(errors);
        return new NewWorkOrder(
            row.FacilityId, fields.IdOf(SuggestionFields.Location), fields.IdOf(SuggestionFields.Asset),
            fields.IdOf(SuggestionFields.Category), fields.IdOf(SuggestionFields.WorkType)!.Value,
            Enum.Parse<WorkPriority>(fields.ValueOf(SuggestionFields.Priority)!), fields.ValueOf(SuggestionFields.Title)!,
            description, SuggestionFields.ReadTime(fields.ValueOf(SuggestionFields.DueAt)),
            SuggestionFields.ReadNumber(fields.ValueOf(SuggestionFields.Estimate)), RemindAt: null,
            consent.Assignment ?? new Assignment(null, null, fields.IdOf(SuggestionFields.Department)), Proof: consent.Proof);
    }

    /// <summary>The asset that the words named is written down, because nobody looks for it after the decision.</summary>
    private void Approve(
        Suggestion row, IReadOnlyList<SuggestedField> shown, Guid userId, Guid workOrderId, bool isExisting)
    {
        row.Fields = [.. shown];
        Decide(row, userId, workOrderId, isExisting, reason: null);
        events.Audit("suggestion.approved", Suggestion.Subject, row.Id, userId, new { workOrderId });
    }

    private void Decide(Suggestion row, Guid userId, Guid? workOrderId, bool isExisting, string? reason)
    {
        row.State = workOrderId is null ? SuggestionState.Rejected : SuggestionState.Approved;
        row.Version++;
        context.Add(new SuggestionDecision
        {
            SuggestionId = row.Id,
            TenantId = row.TenantId,
            IsApproved = workOrderId is not null,
            WorkOrderId = workOrderId,
            IsExistingWork = isExisting,
            Reason = reason,
            Changes = [.. row.Fields.Where(field => field.IsChanged).Select(field => field.Name)],
            DecidedBy = userId,
            DecidedAt = clock.GetUtcNow(),
        });
    }

    /// <param name="Fields">What the order was made from.</param>
    private sealed record Plan(NewWorkOrder Order, IReadOnlyList<SuggestedField> Fields);
}
