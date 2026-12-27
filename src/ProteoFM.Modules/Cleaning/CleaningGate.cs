using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Cleaning;

/// <summary>
/// Decides whether the inspection of a checkpoint may begin. The rounds ask it for every way in, so that the routes of the
/// inspections do not lead around the label.
/// </summary>
public sealed class CleaningGate(ProteoDbContext context, InspectionForms forms, EventRecorder events)
{
    /// <param name="typed">What the camera read or the person typed: the code, or the address of the label. Null for no code.</param>
    internal async Task AdmitAsync(
        InspectionRound round, InspectionRoundCheckpoint checkpoint, string? typed, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!await context.CleaningRounds.AnyAsync(row => row.RoundId == round.Id, cancellationToken))
        {
            return;
        }

        var isConfirmed = await context.CleaningConfirmations.AnyAsync(row => row.CheckpointId == checkpoint.Id, cancellationToken);
        if (typed is not null)
        {
            var labelId = await RequireLabelAsync(checkpoint, typed, cancellationToken);
            if (!isConfirmed)
            {
                context.Add(new CleaningConfirmation
                {
                    TenantId = round.TenantId,
                    CheckpointId = checkpoint.Id,
                    FacilityId = round.FacilityId,
                    ConfirmedBy = userId,
                    ConfirmedAt = now,
                });
                events.Audit(
                    "cleaning.checkpoint_confirmed", InspectionRound.Subject, round.Id, userId,
                    new { checkpointId = checkpoint.Id, labelId });
            }
        }
        else if (!isConfirmed)
        {
            throw CleaningRefusals.NotConfirmed();
        }

        // The round took the newest version, which can be another one than the program was checked with.
        if (!CleaningPhotos.AreAskedBy(await forms.ReadProcedureAsync(checkpoint.ProcedureVersionId, cancellationToken)))
        {
            throw CleaningRefusals.NoPhotos();
        }
    }

    /// <summary>A place of a cleaning round is cleaned, or left out with a reason.</summary>
    internal async Task RequireLeftOutAsync(
        InspectionRound round, CheckpointOutcome outcome, CancellationToken cancellationToken)
    {
        if (outcome != CheckpointOutcome.LeftOut
            && await context.CleaningRounds.AnyAsync(row => row.RoundId == round.Id, cancellationToken))
        {
            throw CleaningRefusals.OnlyLeftOut();
        }
    }

    private async Task<Guid> RequireLabelAsync(
        InspectionRoundCheckpoint checkpoint, string typed, CancellationToken cancellationToken)
    {
        // A camera reads the whole address of the label, which ends with the code.
        var code = LabelCode.Read(typed[(typed.TrimEnd('/', ' ').LastIndexOf('/') + 1)..].TrimEnd('/', ' '));
        return await context.LocationLabels
            .Where(row => row.Code == code && row.RevokedAt == null && row.FacilityId == checkpoint.FacilityId
                && row.LocationId == checkpoint.LocationId)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw CleaningRefusals.WrongPlace();
    }
}
