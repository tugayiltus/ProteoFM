using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ProteoFM.Modules.Procedures;

/// <summary>Looks for everything that keeps a definition from being published.</summary>
public sealed partial class ProcedureCheck
{
    private const string ImagePrefix = "image/";
    private const string SoundPrefix = "audio/";

    private readonly ProcedureField[] fields;
    private readonly Dictionary<Guid, int> positions = [];
    private readonly List<(Guid From, Guid To)> references = [];
    private readonly List<ProcedureFault> faults = [];

    private ProcedureCheck(ProcedureDefinition definition)
    {
        fields = [.. definition.Sections.SelectMany(section => section.Fields)];
        for (var position = 0; position < fields.Length; position++)
        {
            positions.TryAdd(fields[position].Id, position);
        }
    }

    /// <returns>
    /// Every fault, in the order of the definition. A definition with too many sections or fields is not looked at any further.
    /// </returns>
    public static ImmutableArray<ProcedureFault> FindFaults(ProcedureDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var check = new ProcedureCheck(definition);
        check.CheckCounts(definition);
        if (check.faults.Count == 0)
        {
            check.CheckSections(definition);
            check.CheckFields();
            check.CheckLoops();
            check.CheckLength(definition);
        }

        return [.. check.faults.Distinct()];
    }

    [GeneratedRegex(@"\A[a-z]+/[a-z0-9][a-z0-9.+-]{0,99}\z")]
    private static partial Regex ContentType();

    private void CheckCounts(ProcedureDefinition definition)
    {
        if (definition.Sections.Length > ProcedureLimits.MostSections)
        {
            faults.Add(new ProcedureFault(ProcedureFaultKind.TooManySections));
        }

        if (fields.Length > ProcedureLimits.MostFields)
        {
            faults.Add(new ProcedureFault(ProcedureFaultKind.TooManyFields));
        }
    }

    private void CheckSections(ProcedureDefinition definition)
    {
        if (fields.Length == 0)
        {
            faults.Add(new ProcedureFault(ProcedureFaultKind.NoFields));
        }

        var known = new HashSet<Guid>();
        foreach (var section in definition.Sections)
        {
            foreach (var kind in IdFaults(section.Id, known).Concat(TextFaults(section.Title, ProcedureLimits.LongestLabel)))
            {
                faults.Add(new ProcedureFault(kind, SectionId: section.Id));
            }
        }
    }

    private void CheckFields()
    {
        var known = new HashSet<Guid>();
        for (var position = 0; position < fields.Length; position++)
        {
            var field = fields[position];
            Add(field, IdFaults(field.Id, known));
            Add(field, TextFaults(field.Label, ProcedureLimits.LongestLabel));
            Add(field, field.ItemCode?.Length > ProcedureLimits.LongestItemCode, ProcedureFaultKind.TextTooLong);
            Add(field, field.Instructions?.Length > ProcedureLimits.LongestInstructions, ProcedureFaultKind.TextTooLong);
            Add(field, !Enum.IsDefined(field.Phase), ProcedureFaultKind.UnknownPhase);
            CheckType(field);
            CheckCondition(field, position, field.VisibleWhen);
            CheckCondition(field, position, field.RequiredWhen);
        }
    }

    private void CheckType(ProcedureField field)
    {
        switch (field)
        {
            case NumberField number:
                CheckNumber(number);
                break;
            case ScoreField score:
                Add(field, score.Minimum >= score.Maximum, ProcedureFaultKind.WrongLimits);
                break;
            case ChoiceField choice:
                CheckOptions(choice);
                break;
            case MediaField media:
                CheckMedia(media);
                break;
            case PictureField picture:
                Add(field, picture.FileId == Guid.Empty, ProcedureFaultKind.NoId);
                Add(field, field.IsRequired || field.RequiredWhen is not null, ProcedureFaultKind.RequiredInstruction);
                break;
        }
    }

    private void CheckNumber(NumberField field)
    {
        Add(field, TextFaults(field.Unit, ProcedureLimits.LongestUnit));
        Add(field, field.Minimum > field.Maximum, ProcedureFaultKind.WrongLimits);
        if (field.Precision is < 0 or > ProcedureLimits.FinestPrecision)
        {
            Add(field, true, ProcedureFaultKind.WrongPrecision);
            return;
        }

        var limitsFit = field.FitsPrecision(field.Minimum) && field.FitsPrecision(field.Maximum);
        Add(field, !limitsFit, ProcedureFaultKind.WrongLimits);
    }

    private void CheckOptions(ChoiceField field)
    {
        Add(field, field.Options.IsEmpty, ProcedureFaultKind.NoOptions);
        Add(field, field.Options.Length > ProcedureLimits.MostOptions, ProcedureFaultKind.TooManyOptions);
        var known = new HashSet<Guid>();
        foreach (var option in field.Options)
        {
            Add(field, IdFaults(option.Id, known));
            Add(field, TextFaults(option.Label, ProcedureLimits.LongestLabel));
        }
    }

    private void CheckMedia(MediaField field)
    {
        var prefix = field switch
        {
            PhotoField or SignatureField => ImagePrefix,
            SoundField => SoundPrefix,
            _ => "",
        };
        var allFit = field.ContentTypes.Length <= ProcedureLimits.MostContentTypes
            && field.ContentTypes.All(type => type.StartsWith(prefix, StringComparison.Ordinal) && ContentType().IsMatch(type));
        Add(field, field.ContentTypes.IsEmpty, ProcedureFaultKind.NoContentTypes);
        Add(field, !allFit, ProcedureFaultKind.WrongContentTypes);
        Add(field, field.LargestBytes is <= 0 or > ProcedureLimits.LargestFile, ProcedureFaultKind.WrongFileSize);
    }

    private void CheckCondition(ProcedureField field, int position, ProcedureCondition? condition)
    {
        if (condition is null)
        {
            return;
        }

        var parts = 0;
        var open = new Stack<(ProcedureCondition Part, int Depth)>([(condition, 1)]);
        while (open.TryPop(out var current))
        {
            parts++;
            if (parts > ProcedureLimits.MostConditionParts)
            {
                Add(field, true, ProcedureFaultKind.ConditionTooLarge);
                return;
            }

            if (current.Depth > ProcedureLimits.DeepestCondition)
            {
                Add(field, true, ProcedureFaultKind.ConditionTooDeep);
            }
            else if (current.Part is ConditionGroup group)
            {
                Add(field, group.Conditions.IsEmpty, ProcedureFaultKind.EmptyCondition);
                foreach (var part in group.Conditions)
                {
                    open.Push((part, current.Depth + 1));
                }
            }
            else if (current.Part is FieldCondition comparison)
            {
                CheckComparison(field, position, comparison);
            }
        }
    }

    private void CheckComparison(ProcedureField field, int position, FieldCondition comparison)
    {
        if (!positions.TryGetValue(comparison.FieldId, out var target))
        {
            Add(field, true, ProcedureFaultKind.ConditionOnUnknownField);
            return;
        }

        references.Add((field.Id, comparison.FieldId));
        Add(field, target >= position, ProcedureFaultKind.ConditionOnLaterField);
        Add(field, fields[target].Phase > field.Phase, ProcedureFaultKind.ConditionOnLaterPhase);
        var fits = (comparison, fields[target]) switch
        {
            (AnsweredCondition, not PictureField) => true,
            (BooleanCondition, CheckboxField or YesNoField) => true,
            (OptionCondition, ChoiceField) => true,
            (NumberCondition number, NumberField or ScoreField) => Enum.IsDefined(number.Comparison),
            _ => false,
        };
        Add(field, !fits, ProcedureFaultKind.ConditionDoesNotFit);
        var optionIsMissing = comparison is OptionCondition chosen
            && fields[target] is ChoiceField choice
            && choice.Options.All(option => option.Id != chosen.OptionId);
        Add(field, optionIsMissing, ProcedureFaultKind.ConditionOnUnknownOption);
    }

    private void CheckLoops()
    {
        var steps = references.Distinct().ToLookup(reference => reference.From, reference => reference.To);
        foreach (var field in fields)
        {
            Add(field, !Loops.Find(steps, field.Id).IsEmpty, ProcedureFaultKind.ConditionLoop);
        }
    }

    /// <summary>A condition that is too deep or too large cannot be written, and it is a fault already.</summary>
    private void CheckLength(ProcedureDefinition definition)
    {
        var canBeWritten = !faults.Exists(
            fault => fault.Kind is ProcedureFaultKind.ConditionTooDeep or ProcedureFaultKind.ConditionTooLarge);
        if (canBeWritten && ProcedureJson.Write(definition).Length > ProcedureLimits.LongestDefinition)
        {
            faults.Add(new ProcedureFault(ProcedureFaultKind.TooLarge));
        }
    }

    private static IEnumerable<ProcedureFaultKind> IdFaults(Guid id, HashSet<Guid> known)
    {
        if (id == Guid.Empty)
        {
            yield return ProcedureFaultKind.NoId;
        }
        else if (!known.Add(id))
        {
            yield return ProcedureFaultKind.RepeatedId;
        }
    }

    private static IEnumerable<ProcedureFaultKind> TextFaults(string text, int longest)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            yield return ProcedureFaultKind.NoText;
        }

        if (text.Length > longest)
        {
            yield return ProcedureFaultKind.TextTooLong;
        }
    }

    private void Add(ProcedureField field, IEnumerable<ProcedureFaultKind> kinds) =>
        faults.AddRange(kinds.Select(kind => new ProcedureFault(kind, field.Id)));

    private void Add(ProcedureField field, bool isFault, ProcedureFaultKind kind)
    {
        if (isFault)
        {
            faults.Add(new ProcedureFault(kind, field.Id));
        }
    }
}
