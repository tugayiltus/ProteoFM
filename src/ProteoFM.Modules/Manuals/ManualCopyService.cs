using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Assistance;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Vendors;

namespace ProteoFM.Modules.Manuals;

/// <param name="Version">The version of the suggestion that the person chose from.</param>
/// <param name="StepIds">The chosen steps. They keep the order of the suggestion.</param>
/// <param name="ProcedureId">The procedure whose draft gets the steps. Empty starts a new procedure.</param>
/// <param name="ProcedureVersion">The version of that procedure. Is needed together with it.</param>
/// <param name="Code">The code of a new procedure.</param>
/// <param name="Title">The title of a new procedure.</param>
public sealed record ManualStepCopy(
    [property: JsonRequired] int Version, [property: JsonRequired] IReadOnlyList<Guid> StepIds, Guid? ProcedureId = null,
    int? ProcedureVersion = null, string? Code = null, string? Title = null);

/// <param name="ProcedureId">The procedure whose draft has the steps now.</param>
/// <param name="FieldIds">The new fields of the draft, in the order of the steps.</param>
public sealed record CopiedManualSteps(Guid ProcedureId, int ProcedureVersion, IReadOnlyList<Guid> FieldIds);

/// <summary>
/// Copies the steps that a person chose into the draft of a procedure, each with its source (ADR-0086). It never touches a
/// published version, and it publishes nothing.
/// </summary>
public sealed class ManualCopyService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, ProcedureService procedures,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<CopiedManualSteps> CopyAsync(
        ActiveSession active, Guid id, ManualStepCopy copy, WriteKey? key, string procedureCollection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(copy);
        Check(copy);

        // Whoever writes drafts writes them for the whole organization. The suggestion itself follows the site of its asset.
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            if (AccessRules.ScopeOf(grants, Permission.ManageCategories) is not { IsWholeOrganization: true }
                || AccessRules.ScopeOf(grants, Permission.ManageWorkOrders) is not { } scope)
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            await idempotency.EnterAsync(key, token);

            // The second of two persons waits here and finds the suggestion copied.
            await context.LockManualSuggestionAsync(id, token);
            var row = await context.ManualSuggestions.SingleOrDefaultAsync(found => found.Id == id, token)
                ?? throw ManualRefusals.NotFound();
            var asset = await assets.FindAsync(scope, row.AssetId, token);
            var chosen = Choose(row, copy);

            // The procedure comes before the manual, as it does for whoever publishes.
            if (copy.ProcedureId is { } procedureId)
            {
                await context.LockProcedureAsync(procedureId, token);
            }

            var manual = await KeepFittingAsync(asset, row.ManualId, token);
            var section = SectionOf(manual, chosen);
            var procedure = copy.ProcedureId is { } known
                ? await procedures.AddSectionAsync(active, known, copy.ProcedureVersion!.Value, section, token)
                : procedures.StartWith(active, copy.Code!, copy.Title!, section);
            context.AddRange(chosen.Zip(section.Fields, (step, field) => new ProcedureSource
            {
                TenantId = active.TenantId,
                ProcedureId = procedure.Id,
                FieldId = field.Id,
                ManualId = manual.Id,
                Page = step.Page,
                Quote = step.Quote,
                IsQuoteChecked = step.IsQuoteChecked,
            }));
            row.ProcedureId = procedure.Id;
            row.CopiedAt = clock.GetUtcNow();
            row.Version++;
            events.Audit(
                "manual_suggestion.copied", ManualSuggestion.Subject, row.Id, active.UserId,
                new { procedureId = procedure.Id, steps = chosen.Count });
            idempotency.Complete(key, $"{procedureCollection}/{procedure.Id}");
            await context.SaveOrRejectAsync(ProcedureService.CodeTaken, token);
            return new CopiedManualSteps(procedure.Id, procedure.Version, [.. section.Fields.Select(field => field.Id)]);
        }, cancellationToken);
    }

    private static void Check(ManualStepCopy copy)
    {
        var errors = new Dictionary<string, string[]>();
        if (copy.StepIds is not { Count: > 0 })
        {
            errors["stepIds"] = ["required"];
        }

        if (copy.ProcedureId is null)
        {
            errors.CheckText("code", copy.Code, Lengths.Code);
            errors.CheckText("title", copy.Title, Lengths.Name);
        }
        else if (copy.ProcedureVersion is null)
        {
            errors["procedureVersion"] = ["required"];
        }

        RejectedException.ThrowIfAny(errors);
    }

    private static List<SuggestedStep> Choose(ManualSuggestion row, ManualStepCopy copy)
    {
        if (row.CopiedAt is not null)
        {
            throw ManualRefusals.Conflict("manual_suggestion.copied");
        }

        if (row.State != AssistanceState.Done)
        {
            throw ManualRefusals.Conflict("manual_suggestion.not_ready");
        }

        if (row.Version != copy.Version)
        {
            throw ManualRefusals.Conflict("version.conflict");
        }

        var ids = copy.StepIds.ToHashSet();
        var chosen = row.Steps.Where(step => ids.Contains(step.Id)).ToList();
        return chosen.Count == ids.Count ? chosen : throw FieldChecks.NotSupported("stepIds");
    }

    /// <summary>The manual can have ended, and the asset can have another model, since the server read it.</summary>
    private async Task<Manual> KeepFittingAsync(Asset asset, Guid manualId, CancellationToken cancellationToken)
    {
        var manual = await context.KeepManualAsync(manualId, cancellationToken) ?? throw ManualRefusals.NotFound();
        var today = await context.TodayAsync(clock, cancellationToken);
        if (!manual.IsInForce(today))
        {
            throw ManualRefusals.Conflict(ManualRefusals.NotInForce);
        }

        var match = await context.MatchManualsAsync(asset, today, cancellationToken);
        return ManualSuggestionService.Choose(match, manualId);
    }

    private static ProcedureSection SectionOf(Manual manual, List<SuggestedStep> steps) => new()
    {
        Id = Guid.CreateVersion7(),
        Title = FieldChecks.Cut($"{manual.Title} ({manual.Edition})", ProcedureLimits.LongestLabel),
        Fields =
        [
            .. steps.Select(step => new CheckboxField
            {
                Id = Guid.CreateVersion7(),
                Phase = ProcedurePhase.Work,
                Label = step.Label,
                Instructions = step.Instructions,
            }),
        ],
    };
}
