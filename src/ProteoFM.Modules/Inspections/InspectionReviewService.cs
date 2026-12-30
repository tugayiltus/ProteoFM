using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <summary>Takes the word of a person that they looked at the document and the video of a step.</summary>
public sealed class InspectionReviewService(
    ProteoDbContext context, InspectionWriter writer, InspectionForms forms, TimeProvider clock)
{
    /// <summary>The first confirmation of a person stays. A repeated one changes nothing.</summary>
    public Task<InspectionDetails> ConfirmAsync(
        ActiveSession active, Guid id, Guid fieldId, InspectionReviewChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return writer.FillAsync(active, id, key, location, async (row, token) =>
        {
            var form = await forms.ReadAsync(row, token);
            var field = Find(form, fieldId);
            if (change.DocumentId != field.DocumentId)
            {
                throw FieldChecks.NotSupported("documentId");
            }

            if (change.VideoId != field.VideoId)
            {
                throw FieldChecks.NotSupported("videoId");
            }

            if (await context.InspectionReviews.AnyAsync(
                review => review.InspectionId == id && review.FieldId == fieldId && review.ReviewedBy == active.UserId, token))
            {
                return;
            }

            context.Add(new InspectionReview
            {
                TenantId = row.TenantId,
                InspectionId = id,
                FieldId = fieldId,
                ReviewedBy = active.UserId,
                DocumentId = field.DocumentId,
                VideoId = field.VideoId,
                ReviewedAt = clock.GetUtcNow(),
            });
        }, cancellationToken);
    }

    /// <summary>The visible steps that still ask this person to look at their document and video.</summary>
    internal static async Task<List<Guid>> FindOpenAsync(
        ProteoDbContext context, Inspection row, InspectionForm form, Guid userId, CancellationToken cancellationToken)
    {
        var confirmed = await context.InspectionReviews
            .Where(review => review.InspectionId == row.Id && review.ReviewedBy == userId)
            .Select(review => review.FieldId).ToListAsync(cancellationToken);
        return
        [
            .. form.Evaluation.Fields.Select(state => state.FieldId).Where(fieldId =>
                form.Find(fieldId)!.MustReview == true && form.IsVisible(fieldId) && !confirmed.Contains(fieldId)),
        ];
    }

    private static ProcedureField Find(InspectionForm form, Guid fieldId)
    {
        if (form.Find(fieldId) is not { } field || (field.DocumentId ?? field.VideoId) is null)
        {
            throw InspectionRefusals.NotFound();
        }

        return form.IsVisible(fieldId) ? field : throw InspectionRefusals.HiddenField();
    }
}
