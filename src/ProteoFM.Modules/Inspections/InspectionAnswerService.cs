using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

/// <summary>Takes one answer at a time.</summary>
public sealed class InspectionAnswerService(
    ProteoDbContext context, InspectionWriter writer, InspectionForms forms, TimeProvider clock)
{
    public Task<InspectionDetails> AnswerAsync(
        ActiveSession active, Guid id, Guid fieldId, InspectionAnswerChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        if (change.Answer is { } answer && answer.FieldId != fieldId)
        {
            throw FieldChecks.NotSupported("answer");
        }

        return writer.FillAsync(active, id, key, location, async (row, token) =>
        {
            var form = await forms.ReadAsync(row, token);
            if (form.Evaluation.Fields.All(field => field.FieldId != fieldId))
            {
                throw InspectionRefusals.NotFound();
            }

            var version = form.Answers.SingleOrDefault(present => present.Row.FieldId == fieldId)?.Row.Version ?? 0;
            if (version != change.Version)
            {
                throw InspectionRefusals.Outdated();
            }

            var content = Check(form, fieldId, change.Answer);
            row.AnswersVersion++;
            context.Add(new InspectionAnswer
            {
                TenantId = row.TenantId,
                InspectionId = row.Id,
                FieldId = fieldId,
                Version = version + 1,
                Content = content is null ? null : ProcedureJson.WriteAnswer(content),
                AnsweredBy = active.UserId,
                AnsweredAt = clock.GetUtcNow(),
            });
        }, cancellationToken);
    }

    /// <returns>Nothing when the answer says nothing, such as blank text.</returns>
    private static ProcedureAnswer? Check(InspectionForm form, Guid fieldId, ProcedureAnswer? answer)
    {
        if (!form.IsVisible(fieldId))
        {
            throw InspectionRefusals.HiddenField();
        }

        // A file comes as evidence, where the server looks at it itself.
        if (answer is FileAnswer)
        {
            throw InspectionRefusals.WrongAnswer(AnswerFault.WrongType);
        }

        if (answer is null || !ProcedureEvaluator.HasContent(answer))
        {
            return null;
        }

        // "Not applicable" and a photo in the same field contradict each other, so a file of the field stays in the check.
        var others = form.Given.Where(given => given.FieldId != fieldId || given is FileAnswer);
        var fault = ProcedureEvaluator.Evaluate(form.Procedure, [.. others, answer])
            .Fields.Single(field => field.FieldId == fieldId).Fault;
        return fault is { } found ? throw InspectionRefusals.WrongAnswer(found) : answer;
    }
}
