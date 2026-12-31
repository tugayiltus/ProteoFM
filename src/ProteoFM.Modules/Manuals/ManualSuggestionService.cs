using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Manuals;

/// <param name="ManualId">Empty takes the latest one in force that fits the asset and has a clean file.</param>
/// <param name="Language">The language that the steps are wanted in. Empty means the language of the person.</param>
public sealed record NewManualSuggestion(
    [property: JsonRequired] Guid AssetId, Guid? ManualId = null, string? Language = null);

/// <param name="State">
/// How far the server came. Off means that the organization does not use this help; the manual can still be read by hand.
/// </param>
/// <param name="Steps">Each has its page and its quote. An empty list after Done means that no step could be proved.</param>
/// <param name="ProcedureId">The draft that got some of the steps.</param>
public sealed record ManualSuggestionItem(
    Guid Id, Guid AssetId, string AssetCode, string AssetName, ManualItem Manual, string Language, AssistanceState State,
    IReadOnlyList<SuggestedStep> Steps, Guid? ProcedureId, DateTimeOffset? CopiedAt, int Version);

/// <summary>Asks for steps from the manual of exactly the model of an asset (ADR-0086).</summary>
public sealed class ManualSuggestionService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, ManualService manuals, AssistanceGate gate,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<ManualSuggestionItem> CreateAsync(
        ActiveSession active, NewManualSuggestion request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var language = active.LanguageFor(request.Language);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var asset = await assets.FindAsync(scope, request.AssetId, token);
            var match = await context.MatchManualsAsync(asset, await context.TodayAsync(clock, token), token);
            var row = new ManualSuggestion
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                AssetId = asset.Id,
                ManualId = Choose(match, request.ManualId).Id,
                Language = language,
                State = await gate.CheckAsync(AssistanceService.ManualSteps, isOpen: true, token),
                Steps = [],
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            if (row.State == AssistanceState.Waiting)
            {
                events.Publish(
                    ManualStepDelivery.RequestedEvent, $"{row.Id}",
                    new ManualStepsRequested(ManualStepsRequested.CurrentSchema, row.Id));
            }

            context.Add(row);
            events.Audit("manual_suggestion.created", ManualSuggestion.Subject, row.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{row.Id}");
            await context.SaveChangesAsync(token);
            return await DescribeAsync(row, asset, token);
        }, cancellationToken);
    }

    public Task<ManualSuggestionItem> GetAsync(ActiveSession active, Guid id, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            var row = await context.ManualSuggestions.AsNoTracking().SingleOrDefaultAsync(found => found.Id == id, token)
                ?? throw ManualRefusals.NotFound();
            return await DescribeAsync(row, await assets.FindAsync(scope, row.AssetId, token), token);
        }, cancellationToken);

    /// <summary>A manual that the person names has to fit as strictly as one that the server finds.</summary>
    internal static Manual Choose(ManualMatch match, Guid? manualId)
    {
        if (match.Reason is { } reason)
        {
            throw ManualRefusals.Conflict(reason);
        }

        if (manualId is null)
        {
            return match.Usable[0];
        }

        return match.Usable.SingleOrDefault(row => row.Id == manualId)
            ?? throw ManualRefusals.Conflict(match.InForce.Any(row => row.Id == manualId)
                ? ManualRefusals.FileNotReady
                : ManualRefusals.NoneFits);
    }

    private async Task<ManualSuggestionItem> DescribeAsync(
        ManualSuggestion row, Asset asset, CancellationToken cancellationToken)
    {
        var manual = await context.Manuals.AsNoTracking().SingleAsync(found => found.Id == row.ManualId, cancellationToken);
        var described = await manuals.DescribeAsync(
            [manual], await context.TodayAsync(clock, cancellationToken), cancellationToken);
        return new ManualSuggestionItem(
            row.Id, row.AssetId, asset.Code, asset.Name, described[0], row.Language, row.State, row.Steps, row.ProcedureId,
            row.CopiedAt, row.Version);
    }
}

internal static class ManualSuggestionQueries
{
    /// <summary>Waits for whoever changes this suggestion.</summary>
    public static Task LockManualSuggestionAsync(
        this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.manual_suggestions WHERE id = {id} FOR UPDATE", cancellationToken);
}
