using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <summary>What a person says about one kind of failure. Each rating is from 1 to 10.</summary>
public sealed record FailureRating(
    string Effect, string Cause, string? Control, [property: JsonRequired] int Severity,
    [property: JsonRequired] int Occurrence, [property: JsonRequired] int Detection);

/// <param name="AssetId">The asset. Null for a whole category.</param>
/// <param name="CategoryId">The category of assets. Null for one asset.</param>
public sealed record NewFailureAnalysis(
    Guid? AssetId, Guid? CategoryId, [property: JsonRequired] Guid FailureModeId, FailureRating Rating);

/// <param name="Reason">Why it is changed. It stays in the history.</param>
public sealed record FailureAnalysisUpdate(
    [property: JsonRequired] int Version, FailureRating Rating, [property: JsonRequired] bool IsActive, string Reason);

public sealed record FailureAnalysisFilter(Guid? FacilityId, Guid? AssetId, Guid? CategoryId, bool? IsActive);

/// <param name="ProductOfRatings">Severity times occurrence times detection. It only orders, it is no probability.</param>
public sealed record FailureAnalysisItem(
    Guid Id, AssetReference? Asset, Guid? CategoryId, string? CategoryName, Guid FailureModeId, string FailureMode,
    FailureRating Rating, int ProductOfRatings, bool IsActive, string? CreatedBy, DateTimeOffset CreatedAt,
    int Version);

/// <summary>The values until a change.</summary>
public sealed record FailureAnalysisChangeItem(
    Guid Id, FailureRating Rating, int ProductOfRatings, bool IsActive, string Reason, string? ChangedBy,
    DateTimeOffset ChangedAt);

/// <summary>Keeps the analysis of kinds of failure (FMEA) of assets and of categories of assets.</summary>
public sealed class FailureAnalysisService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, MaintenanceNames names,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const string Taken = "version.conflict";

    /// <param name="active">The session.</param>
    /// <param name="filter">With an asset, the answer also holds what is said about its category.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    public Task<Page<FailureAnalysisItem>> ListAsync(
        ActiveSession active, FailureAnalysisFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var seen = assets.Within(scope).Where(row => (filter.AssetId == null || row.Id == filter.AssetId)
                && (filter.FacilityId == null || row.FacilityId == filter.FacilityId));
            var isNarrow = filter.AssetId is not null || filter.FacilityId is not null;
            var rows = context.FailureAnalyses.AsNoTracking().Where(row => (row.AssetId == null
                    ? !isNarrow || seen.Any(asset => asset.CategoryId == row.CategoryId)
                    : seen.Any(asset => asset.Id == row.AssetId))
                && (filter.CategoryId == null || row.CategoryId == filter.CategoryId)
                && (filter.IsActive == null || row.IsActive == filter.IsActive));
            var found = await rows.OrderByDescending(row => row.Severity * row.Occurrence * row.Detection)
                .ThenBy(row => row.Id).Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<FailureAnalysisItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<Page<FailureAnalysisChangeItem>> ReadHistoryAsync(
        ActiveSession active, Guid id, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ViewAssets, async (scope, token) =>
        {
            var seen = assets.Within(scope);
            if (!await context.FailureAnalyses.AnyAsync(
                row => row.Id == id && (row.AssetId == null || seen.Any(asset => asset.Id == row.AssetId)), token))
            {
                throw NotFound();
            }

            var rows = context.FailureAnalysisChanges.AsNoTracking().Where(row => row.AnalysisId == id);
            var found = await rows.OrderByDescending(row => row.ChangedAt).ThenByDescending(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            var users = await names.ReadUsersAsync(found.Select(row => (Guid?)row.ChangedBy), token);
            return new Page<FailureAnalysisChangeItem>(
                found.ConvertAll(row => new FailureAnalysisChangeItem(
                    row.Id, new(row.Effect, row.Cause, row.Control, row.Severity, row.Occurrence, row.Detection),
                    row.Severity * row.Occurrence * row.Detection, row.IsActive, row.Reason,
                    users.GetValueOrDefault(row.ChangedBy), row.ChangedAt)),
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<FailureAnalysisItem> CreateAsync(
        ActiveSession active, NewFailureAnalysis request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = ErrorsOf(request.Rating);
        if (request.AssetId is null == request.CategoryId is null)
        {
            errors["assetId"] = ["failure_analysis.one_target"];
        }

        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            await RequireTargetAsync(scope, request, token);
            if (!await context.FailureModes.AnyAsync(row => row.Id == request.FailureModeId && row.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("failureModeId");
            }

            var analysis = new FailureAnalysis
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = request.AssetId,
                CategoryId = request.CategoryId,
                FailureModeId = request.FailureModeId,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            Apply(analysis, request.Rating);
            context.Add(analysis);
            events.Audit("failure_analysis.created", FailureAnalysis.Subject, analysis.Id, active.UserId);
            return analysis;
        }, cancellationToken);
    }

    public Task<FailureAnalysisItem> UpdateAsync(
        ActiveSession active, Guid id, FailureAnalysisUpdate change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = ErrorsOf(change.Rating);
        errors.CheckText("reason", change.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return WriteAsync(active, key, collection, async (scope, token) =>
        {
            var seen = assets.Within(scope);
            // What is seen is only read. Without AsTracking this row would be too, and its change would not be saved.
            var analysis = await context.FailureAnalyses
                .Where(row => row.Id == id && (row.AssetId == null || seen.Any(asset => asset.Id == row.AssetId)))
                .AsTracking().SingleOrDefaultAsync(token)
                ?? throw NotFound();
            RequireWhole(scope, analysis.CategoryId);
            if (analysis.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            context.Add(new FailureAnalysisChange
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AnalysisId = id,
                Effect = analysis.Effect,
                Cause = analysis.Cause,
                Control = analysis.Control,
                Severity = analysis.Severity,
                Occurrence = analysis.Occurrence,
                Detection = analysis.Detection,
                IsActive = analysis.IsActive,
                Reason = change.Reason.Trim(),
                ChangedBy = active.UserId,
                ChangedAt = clock.GetUtcNow(),
            });
            Apply(analysis, change.Rating);
            analysis.IsActive = change.IsActive;
            analysis.Version++;
            events.Audit("failure_analysis.changed", FailureAnalysis.Subject, id, active.UserId);
            return analysis;
        }, cancellationToken);
    }

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    /// <summary>A category belongs to every site, so only a person for the whole organization may rate it.</summary>
    private static void RequireWhole(AccessScope scope, Guid? categoryId)
    {
        if (categoryId is not null && scope.FacilityIds is not null)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private static Dictionary<string, string[]> ErrorsOf(FailureRating? rating)
    {
        var errors = new Dictionary<string, string[]>();
        if (rating is null)
        {
            errors["rating"] = ["required"];
            return errors;
        }

        errors.CheckText("rating.effect", rating.Effect, Lengths.Reason);
        errors.CheckText("rating.cause", rating.Cause, Lengths.Reason);
        errors.CheckOptionalText("rating.control", rating.Control, Lengths.Reason);
        foreach (var (field, value) in new[]
        {
            ("rating.severity", rating.Severity), ("rating.occurrence", rating.Occurrence),
            ("rating.detection", rating.Detection),
        })
        {
            if (value is < FailureAnalysis.LowestRating or > FailureAnalysis.HighestRating)
            {
                errors[field] = ["invalid"];
            }
        }

        return errors;
    }

    private static void Apply(FailureAnalysis analysis, FailureRating rating)
    {
        analysis.Effect = rating.Effect.Trim();
        analysis.Cause = rating.Cause.Trim();
        analysis.Control = string.IsNullOrWhiteSpace(rating.Control) ? null : rating.Control.Trim();
        analysis.Severity = rating.Severity;
        analysis.Occurrence = rating.Occurrence;
        analysis.Detection = rating.Detection;
    }

    private async Task RequireTargetAsync(
        AccessScope scope, NewFailureAnalysis request, CancellationToken cancellationToken)
    {
        RequireWhole(scope, request.CategoryId);
        if (request.AssetId is { } assetId)
        {
            var asset = await assets.Within(scope).Where(row => row.Id == assetId && row.IsActive)
                .Select(row => new { IsSample = row.SampleSetId != null }).SingleOrDefaultAsync(cancellationToken)
                ?? throw WorkOrderRefusals.WrongTarget("assetId");
            if (asset.IsSample)
            {
                throw WorkOrderRefusals.SampleNotAllowed();
            }

            return;
        }

        var category = await context.AssetCategories.Where(row => row.Id == request.CategoryId)
            .Select(row => new { IsSample = row.SampleSetId != null }).SingleOrDefaultAsync(cancellationToken)
            ?? throw WorkOrderRefusals.WrongTarget("categoryId");
        if (category.IsSample)
        {
            throw WorkOrderRefusals.SampleNotAllowed();
        }
    }

    private Task<FailureAnalysisItem> WriteAsync(
        ActiveSession active, WriteKey? key, string collection,
        Func<AccessScope, CancellationToken, Task<FailureAnalysis>> write, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageAssets, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageAssets, token);
            var analysis = await write(scope, token);
            idempotency.Complete(key, $"{collection}/{analysis.Id}");
            await context.SaveOrRejectAsync(Taken, token);
            return (await DescribeAsync([analysis], token))[0];
        }, cancellationToken);

    private async Task<List<FailureAnalysisItem>> DescribeAsync(
        List<FailureAnalysis> rows, CancellationToken cancellationToken)
    {
        var known = await names.ReadAssetsAsync(
            [.. rows.Select(row => row.AssetId).OfType<Guid>().Distinct()], cancellationToken);
        var categoryIds = rows.Select(row => row.CategoryId).OfType<Guid>().Distinct().ToList();
        var categories = await context.AssetCategories.AsNoTracking().Where(row => categoryIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var modeIds = rows.Select(row => row.FailureModeId).Distinct().ToList();
        var modes = await context.FailureModes.AsNoTracking().Where(row => modeIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        var users = await names.ReadUsersAsync(rows.Select(row => (Guid?)row.CreatedBy), cancellationToken);
        return rows.ConvertAll(row => new FailureAnalysisItem(
            row.Id, row.AssetId is { } asset ? known[asset].Reference : null, row.CategoryId,
            row.CategoryId is { } category ? categories[category] : null, row.FailureModeId, modes[row.FailureModeId],
            new(row.Effect, row.Cause, row.Control, row.Severity, row.Occurrence, row.Detection),
            row.Severity * row.Occurrence * row.Detection, row.IsActive, users.GetValueOrDefault(row.CreatedBy),
            row.CreatedAt, row.Version));
    }
}
