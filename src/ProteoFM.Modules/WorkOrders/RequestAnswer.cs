using System.Text.Json;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>What a person entered in one field. Exactly the value that fits the type of the field is set.</summary>
/// <param name="FieldId">The field.</param>
/// <param name="Text">For a text and a barcode.</param>
/// <param name="Number">For a number and a score.</param>
/// <param name="Yes">For a checkbox and yes/no.</param>
/// <param name="OptionIds">For both kinds of choice.</param>
/// <param name="Date">For a date.</param>
/// <param name="Latitude">For a place, together with the longitude.</param>
/// <param name="Longitude">For a place, together with the latitude.</param>
/// <param name="FileId">For a photo, a signature and a file: one that this person has sent for it.</param>
public sealed record RequestAnswer(
    [property: JsonRequired] Guid FieldId, string? Text = null, decimal? Number = null, bool? Yes = null,
    IReadOnlyList<Guid>? OptionIds = null, DateOnly? Date = null, decimal? Latitude = null, decimal? Longitude = null,
    Guid? FileId = null);

/// <summary>Turns the answers of a request into those of the engine, and stores them.</summary>
internal static class RequestAnswers
{
    private const string Property = "answers";
    private const string NotSupported = "not_supported";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Write(IEnumerable<RequestAnswer> answers) => JsonSerializer.Serialize(answers, Options);

    public static IReadOnlyList<RequestAnswer> Read(string json) =>
        JsonSerializer.Deserialize<List<RequestAnswer>>(json, Options)!;

    /// <summary>Holds more answers than a form can have fields, or an empty one. Costs nothing, so it comes first.</summary>
    public static void CheckCount(IReadOnlyList<RequestAnswer>? answers)
    {
        if (answers is not null && (answers.Count > ProcedureLimits.MostFields || answers.Any(answer => answer is null)))
        {
            throw FieldChecks.NotSupported(Property);
        }
    }

    /// <summary>Goes through form and answers once.</summary>
    /// <param name="form">The fields.</param>
    /// <param name="answers">What the person sent.</param>
    /// <param name="findFile">The file behind an answer, or null when it is not one for this answer.</param>
    /// <exception cref="RejectedException">An answer does not have the value for its field, or there is no such field.</exception>
    public static IReadOnlyList<ProcedureAnswer> Convert(
        CheckedProcedure form, IReadOnlyList<RequestAnswer> answers, Func<MediaField, Guid, FileAnswer?> findFile)
    {
        var fields = FieldsOf(form.Definition).ToDictionary(field => field.Id);
        var errors = new Dictionary<string, string[]>();
        var converted = new List<ProcedureAnswer>(answers.Count);
        foreach (var answer in answers)
        {
            if (fields.TryGetValue(answer.FieldId, out var field) && Convert(field, answer, findFile) is { } fitting)
            {
                converted.Add(fitting);
            }
            else
            {
                errors[NameOf(answer.FieldId)] = [NotSupported];
            }
        }

        RejectedException.ThrowIfAny(errors);
        return converted;
    }

    /// <exception cref="RejectedException">
    /// An answer is missing or wrong, or it belongs to a hidden field. A hidden answer is refused and not dropped, because the
    /// person would otherwise not learn that it was not sent.
    /// </exception>
    public static void Require(CheckedProcedure form, IReadOnlyList<ProcedureAnswer> answers)
    {
        var given = answers.Select(answer => answer.FieldId).ToHashSet();
        var errors = new Dictionary<string, string[]>();
        foreach (var state in ProcedureEvaluator.Evaluate(form, answers).Fields)
        {
            if (state.Fault is { } fault)
            {
                errors[NameOf(state.FieldId)] = [fault switch
                {
                    AnswerFault.Missing => "required",
                    AnswerFault.TooLong => "too_long",
                    _ => NotSupported,
                }];
            }
            else if (!state.IsVisible && given.Contains(state.FieldId))
            {
                errors[NameOf(state.FieldId)] = [NotSupported];
            }
        }

        RejectedException.ThrowIfAny(errors);
    }

    /// <summary>True for an answer with nothing in it, such as a text of spaces.</summary>
    public static bool IsEmpty(RequestAnswer answer) => answer is
    {
        Number: null, Yes: null, Date: null, Latitude: null, Longitude: null, OptionIds: null or { Count: 0 },
    } && string.IsNullOrWhiteSpace(answer.Text) && (answer.FileId ?? Guid.Empty) == Guid.Empty;

    public static IEnumerable<ProcedureField> FieldsOf(ProcedureDefinition definition) =>
        definition.Sections.SelectMany(section => section.Fields);

    private static string NameOf(Guid fieldId) => $"{Property}.{fieldId}";

    /// <summary>Null when the value for this type of field is missing or when there is another one next to it.</summary>
    private static ProcedureAnswer? Convert(
        ProcedureField field, RequestAnswer answer, Func<MediaField, Guid, FileAnswer?> findFile)
    {
        var id = field.Id;
        return (field, answer) switch
        {
            (TextField or BarcodeField, { Text: { } text }) when answer == new RequestAnswer(id, Text: text) =>
                new TextAnswer(id, text),
            (NumberField or ScoreField, { Number: { } number }) when answer == new RequestAnswer(id, Number: number) =>
                new NumberAnswer(id, number),
            (CheckboxField or YesNoField, { Yes: { } yes }) when answer == new RequestAnswer(id, Yes: yes) =>
                new BooleanAnswer(id, yes),
            (ChoiceField, { OptionIds: { } options }) when answer == new RequestAnswer(id, OptionIds: options) =>
                new ChoiceAnswer(id, [.. options]),
            (DateField, { Date: { } date }) when answer == new RequestAnswer(id, Date: date) => new DateAnswer(id, date),
            (PlaceField, { Latitude: { } latitude, Longitude: { } longitude })
                when answer == new RequestAnswer(id, Latitude: latitude, Longitude: longitude) =>
                new PlaceAnswer(id, latitude, longitude),
            (MediaField media, { FileId: { } file }) when answer == new RequestAnswer(id, FileId: file) =>
                findFile(media, file),
            _ => null,
        };
    }
}
