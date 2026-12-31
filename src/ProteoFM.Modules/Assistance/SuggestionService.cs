using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Translations;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Assistance;

/// <param name="Language">In which the server answers. A recording has its own.</param>
/// <param name="FacilityId">The site. A finding and an alarm know it themselves.</param>
/// <param name="CategoryId">What it is about. Without a category only an organization that sends everything asks the server.</param>
/// <param name="AssetId">The asset, when the person knows it already.</param>
/// <param name="Text">The words of a text, or what the person adds to a picture.</param>
/// <param name="SourceId">The transcript, the picture, the finding or the alarm.</param>
public sealed record NewSuggestion(
    [property: JsonRequired] SuggestionKind Kind, string? Language = null, Guid? FacilityId = null, Guid? CategoryId = null,
    Guid? AssetId = null, string? Text = null, Guid? SourceId = null);

/// <summary>All fields as the person wants them. What is left out is empty.</summary>
/// <param name="IsAssetDecided">True when the person looked at the assets, also when none of them fits.</param>
public sealed record SuggestionChange(
    [property: JsonRequired] int Version, string? Title, Guid? WorkTypeId, Guid? CategoryId, WorkPriority? Priority,
    string? Summary, string? Symptom, string? Steps, Guid? AssetId, Guid? LocationId, Guid? DepartmentId,
    int? EstimateMinutes, DateTimeOffset? DueAt, bool IsAssetDecided = false);

/// <summary>Either a new suggestion, or the work that is there for the same matter already.</summary>
public sealed record SuggestionStart(SuggestionItem? Suggestion, SuggestionWork? ExistingWork);

/// <summary>Makes and corrects suggestions. None of them is work, see <see cref="SuggestionApproval"/> (ADR-0080).</summary>
public sealed class SuggestionService(
    ProteoDbContext context, OrganizationAccess access, SuggestionAccess visibility, SuggestionSources sources,
    SuggestionReader reader, SuggestionGrounds grounds, TranslationSources sensitivity, PlaceRules places,
    AssistanceGate gate, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<SuggestionStart> CreateAsync(
        ActiveSession active, NewSuggestion request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalLanguage("language", request.Language);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var source = await sources.ReadAsync(active, grants, request, token);
            if (await sources.FindWorkAsync(source.TranscriptId, source.FindingId, source.AlarmId, token) is { } workId)
            {
                return new SuggestionStart(
                    null, await visibility.FindWorkAsync(grants, active.UserId, workId, token) ?? throw WorkExists());
            }

            var categoryId = source.Fields.IdOf(SuggestionFields.Category);
            await RequireCategoryAsync(active.UserId, source.FacilityId, categoryId, token);
            if (source.Fields.IdOf(SuggestionFields.Asset) is { } assetId)
            {
                await places.FindAsync(source.FacilityId, locationId: null, assetId, token);
            }

            var isOpen = source.IsOriginOpen
                && await IsOpenAsync(categoryId, source.Fields.IdOf(SuggestionFields.WorkType), token);
            var row = new Suggestion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = source.FacilityId,
                Kind = request.Kind,
                TranscriptId = source.TranscriptId,
                FileId = source.FileId,
                FindingId = source.FindingId,
                AlarmId = source.AlarmId,
                SourceText = source.Text,
                SourceVersion = source.Version,
                CategoryId = categoryId,
                WorkTypeId = source.Fields.IdOf(SuggestionFields.WorkType),
                Language = source.Language,
                State = SuggestionState.Open,
                Draft = await gate.CheckAsync(AssistanceService.Drafting, isOpen, token),
                Fields = source.Fields,
                IsAssetDecided = source.IsAssetDecided,
                OfferedGrounds = [],
                CitedGrounds = [],
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            if (row.Draft == AssistanceState.Waiting)
            {
                row.OfferedGrounds = await OfferAsync(row, grants, active.UserId, token);
                events.Publish(
                    SuggestionDelivery.RequestedEvent, $"{row.Id}",
                    new SuggestionRequested(SuggestionRequested.CurrentSchema, row.Id));
            }

            context.Add(row);
            events.Audit("suggestion.created", Suggestion.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveChangesAsync(token);
            return new SuggestionStart(await reader.DescribeAsync(row, grants, active.UserId, token), null);
        }, cancellationToken);
    }

    public Task<SuggestionItem> UpdateAsync(
        ActiveSession active, Guid id, SuggestionChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        RejectedException.ThrowIfAny(ErrorsOf(change));
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await reader.FindAsync(grants, active.UserId, id, token);
            var row = await HoldAsync(id, change.Version, token);
            if (change.CategoryId != row.CategoryId)
            {
                if (await context.IsSensitiveAsync(row.CategoryId, token))
                {
                    // Everybody who plans the site could read it then.
                    throw WorkOrderRefusals.WrongTarget("categoryId");
                }

                await RequireCategoryAsync(active.UserId, row.FacilityId, change.CategoryId, token);
            }

            if (change.WorkTypeId is { } typeId && typeId != row.WorkTypeId)
            {
                await context.RequireWorkTypeAsync(active.UserId, typeId, token);
                if (!await context.WorkTypes.AnyAsync(type => type.Id == typeId && type.IsActive, token))
                {
                    throw WorkOrderRefusals.WrongTarget("workTypeId");
                }
            }

            if (change.DepartmentId is { } departmentId && !await context.Departments.AnyAsync(
                department => department.Id == departmentId && department.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("departmentId");
            }

            await places.FindAsync(row.FacilityId, change.LocationId, change.AssetId, token);
            Apply(row, change, await reader.ViewAsync(row, token));
            row.Version++;
            events.Audit("suggestion.changed", Suggestion.Subject, row.Id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Holds an open suggestion as the person saw it.</summary>
    internal async Task<Suggestion> HoldAsync(Guid id, int version, CancellationToken cancellationToken)
    {
        await context.LockSuggestionAsync(id, cancellationToken);
        var row = await context.Suggestions.SingleAsync(found => found.Id == id, cancellationToken);
        if (row.State != SuggestionState.Open)
        {
            throw new RejectedException(RejectionKind.Conflict, "suggestion.decided");
        }

        return row.Version == version ? row : throw new RejectedException(RejectionKind.Conflict, "version.conflict");
    }

    internal static RejectedException WorkExists() => new(RejectionKind.Conflict, WorkExistsCode);

    internal const string WorkExistsCode = "suggestion.work_exists";

    private static void Apply(Suggestion row, SuggestionChange change, SuggestionView view)
    {
        var values = new Dictionary<string, string?>
        {
            [SuggestionFields.Title] = Clean(change.Title),
            [SuggestionFields.WorkType] = change.WorkTypeId?.ToString(),
            [SuggestionFields.Category] = change.CategoryId?.ToString(),
            [SuggestionFields.Priority] = change.Priority?.ToString(),
            [SuggestionFields.Summary] = Clean(change.Summary),
            [SuggestionFields.Symptom] = Clean(change.Symptom),
            [SuggestionFields.Steps] = Clean(change.Steps),
            [SuggestionFields.Asset] = change.AssetId?.ToString(),
            [SuggestionFields.Location] = change.LocationId?.ToString(),
            [SuggestionFields.Department] = change.DepartmentId?.ToString(),
            [SuggestionFields.Estimate] = SuggestionFields.Write(change.EstimateMinutes),
            [SuggestionFields.DueAt] = SuggestionFields.Write(change.DueAt),
        };

        // Without a word of the person the asset stays open, so that the search can still find it.
        var isDecided = row.IsAssetDecided || change.IsAssetDecided
            || values[SuggestionFields.Asset] != view.Fields.ValueOf(SuggestionFields.Asset);
        row.Fields =
        [
            .. row.Fields.Select(field => !values.TryGetValue(field.Name, out var value)
                ? field
                : field.Name != SuggestionFields.Asset
                    ? field.With(value)
                    : isDecided ? view.Fields.First(shown => shown.Name == SuggestionFields.Asset).With(value) : field),
        ];
        row.IsAssetDecided = isDecided;
        row.CategoryId = change.CategoryId;
        row.WorkTypeId = change.WorkTypeId;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Dictionary<string, string[]> ErrorsOf(SuggestionChange change)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckOptionalText("title", change.Title, Lengths.Name);
        errors.CheckOptionalText("summary", change.Summary, Lengths.Description);
        errors.CheckOptionalText("symptom", change.Symptom, Lengths.Description);
        errors.CheckOptionalText("steps", change.Steps, Lengths.Description);
        if (!errors.ContainsKey("steps") && SuggestionFields.DescriptionOf(Clean(change.Summary), Clean(change.Steps)).Length > Lengths.Description)
        {
            // Both of them make the description of the work.
            errors["steps"] = ["too_long"];
        }

        if (change.EstimateMinutes is < 1 or > WorkOrderService.LongestEstimate)
        {
            errors["estimateMinutes"] = ["work_order.estimate_range"];
        }

        if (change.Priority is { } priority && !Enum.IsDefined(priority))
        {
            errors["priority"] = ["not_supported"];
        }

        return errors;
    }

    /// <summary>The category is in use, and a sensitive one is handled by this person.</summary>
    private async Task RequireCategoryAsync(
        Guid userId, Guid facilityId, Guid? categoryId, CancellationToken cancellationToken)
    {
        if (categoryId is not null
            && (!await context.RequestCategories.AnyAsync(row => row.Id == categoryId && row.IsActive, cancellationToken)
                || !await context.Memberships.Where(member => member.UserId == userId)
                    .WhoMayHandle(context, categoryId, facilityId).AnyAsync(cancellationToken)))
        {
            throw WorkOrderRefusals.WrongTarget("categoryId");
        }
    }

    private async Task<bool> IsOpenAsync(Guid? categoryId, Guid? typeId, CancellationToken cancellationToken) =>
        await gate.IsOpenAsync(categoryId, cancellationToken) && await sensitivity.IsOpenTypeAsync(typeId, cancellationToken);

    /// <summary>What the server may lean on: only what this person sees, and only what may leave the installation.</summary>
    private async Task<Guid[]> OfferAsync(
        Suggestion row, IReadOnlyCollection<AccessGrant> grants, Guid userId, CancellationToken cancellationToken)
    {
        var view = await reader.ViewAsync(row, cancellationToken);
        if (view.Fields.IdOf(SuggestionFields.Asset) is not { } assetId)
        {
            return [];
        }

        var found = await grounds.FindAsync(visibility.WorksOf(grants, userId), row.FacilityId, assetId, cancellationToken);
        if (await gate.CheckAsync(AssistanceService.Drafting, isOpen: false, cancellationToken) != AssistanceState.Waiting)
        {
            found = await grounds.OnlyOpenAsync(found, cancellationToken);
        }

        return [.. found.Select(ground => ground.Id)];
    }
}

internal static class SuggestionQueries
{
    /// <summary>Holds a suggestion until the transaction ends.</summary>
    public static Task LockSuggestionAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"SELECT 1 FROM org.suggestions WHERE id = {id} FOR UPDATE", cancellationToken);
}
