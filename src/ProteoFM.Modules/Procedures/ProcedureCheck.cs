using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace ProteoFM.Modules.Procedures;

/// <summary>Looks for everything that makes a definition unsound, whether it is a draft or a published version that is read again.
/// <see cref="ProcedurePublishing"/> adds the rules that count only for publishing.</summary>
public sealed partial class ProcedureCheck
{
    private const string ImagePrefix = "image/";
    private const string SoundPrefix = "audio/";
    private const string AddressStart = "https://";

    private readonly ProcedureField[] fields;
    private readonly Dictionary<Guid, int> positions = [];
    private readonly List<(Guid From, Guid To)> references = [];
    private readonly Dictionary<Guid, HashSet<Guid>> optionIds = [];
    private readonly List<ProcedureFault> faults = [];

    private ProcedureCheck(ProcedureDefinition definition)
    {
        fields = [.. definition.Sections.Present().SelectMany(section => section.Fields.Present())];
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
        }

        return [.. check.faults.Distinct()];
    }

    [GeneratedRegex(@"\A[a-z]+/[a-z0-9][a-z0-9.+-]{0,99}\z")]
    private static partial Regex ContentType();

    private void CheckCounts(ProcedureDefinition definition)
    {
        if (definition.Sections.Present().Length > ProcedureLimits.MostSections)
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
        if (definition.Sections.HasGap())
        {
            faults.Add(new ProcedureFault(ProcedureFaultKind.NoValue));
        }

        if (fields.Length == 0)
        {
            faults.Add(new ProcedureFault(ProcedureFaultKind.NoFields));
        }

        var known = new HashSet<Guid>();
        foreach (var section in definition.Sections.Present())
        {
            if (section.Fields.HasGap())
            {
                faults.Add(new ProcedureFault(ProcedureFaultKind.NoValue, SectionId: section.Id));
            }

            var kinds = IdFaults(section.Id, known)
                .Concat(TextFaults(section.Title, ProcedureLimits.LongestLabel))
                .Concat(ContentFaults(section.Code ?? "", ProcedureLimits.LongestItemCode))
                .Concat(ContentFaults(section.Number ?? "", ProcedureLimits.LongestItemCode));
            foreach (var kind in kinds)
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
            Add(field, ContentFaults(field.ItemCode ?? "", ProcedureLimits.LongestItemCode));
            Add(field, ContentFaults(field.Instructions ?? "", ProcedureLimits.LongestInstructions));
            Add(field, !Enum.IsDefined(field.Phase), ProcedureFaultKind.UnknownPhase);
            CheckContents(field);
            CheckType(field);
            CheckCondition(field, position, field.VisibleWhen);
            CheckCondition(field, position, field.RequiredWhen);
        }
    }

    /// <summary>What a step can hold besides its question. Whether a person, a file or an asset is there counts for publishing.</summary>
    private void CheckContents(ProcedureField field)
    {
        Add(field, field.ResponsibleId is not null && field.ResponsibleRole is not null, ProcedureFaultKind.TwoResponsible);
        Add(field, field.ResponsibleRole is { } role && !Enum.IsDefined(role), ProcedureFaultKind.UnknownRole);
        Add(field, ContentFaults(field.Note ?? "", ProcedureLimits.LongestNote));
        if (field.WebAddress is { } address)
        {
            Add(field, ContentFaults(address, ProcedureLimits.LongestAddress));
            Add(field, !IsWebAddress(address), ProcedureFaultKind.WrongAddress);
        }

        Add(
            field,
            (field is PictureField && field.MayBeNotApplicable is not null)
                || (field.Weight is not null && !ItemJudge.CanWeigh(field))
                || ((field.IsCritical ?? field.NeedsPhotoOnFailure) is not null && !ItemJudge.CanFail(field))
                || (field.MustReview is not null && (field.DocumentId ?? field.VideoId) is null),
            ProcedureFaultKind.MisplacedMark);
        Add(field, field.Weight is < 1 or > ProcedureLimits.LargestWeight, ProcedureFaultKind.WrongWeight);
        Guid?[] ids = [field.ResponsibleId, field.DocumentId, field.VideoId, field.AssetId];
        Add(field, ids.Contains(Guid.Empty), ProcedureFaultKind.NoId);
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
                Add(field, !NumberScale.Of(score)!.HasSoundExpectation, ProcedureFaultKind.WrongExpectedRange);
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
        var scale = NumberScale.Of(field)!;
        if (scale.HasSoundPrecision)
        {
            Add(field, !scale.HasSoundLimits, ProcedureFaultKind.WrongLimits);
            Add(field, !scale.HasSoundExpectation, ProcedureFaultKind.WrongExpectedRange);
        }
        else
        {
            Add(field, true, ProcedureFaultKind.WrongPrecision);
            Add(field, field.Minimum > field.Maximum, ProcedureFaultKind.WrongLimits);
        }
    }

    private void CheckOptions(ChoiceField field)
    {
        var options = field.Options.Present();
        Add(field, field.Options.HasGap(), ProcedureFaultKind.NoValue);
        Add(field, options.Length == 0, ProcedureFaultKind.NoOptions);
        if (options.Length > ProcedureLimits.MostOptions)
        {
            // Such a draft is not stored, so a person gains nothing from the faults of the single options.
            Add(field, true, ProcedureFaultKind.TooManyOptions);
            return;
        }

        var known = new HashSet<Guid>();
        foreach (var option in options)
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
        var contentTypes = field.ContentTypes.Present();
        var allFit = contentTypes.Length <= ProcedureLimits.MostContentTypes
            && contentTypes.All(type => type.StartsWith(prefix, StringComparison.Ordinal) && ContentType().IsMatch(type));
        Add(field, field.ContentTypes.HasGap(), ProcedureFaultKind.NoValue);
        Add(field, contentTypes.Length == 0, ProcedureFaultKind.NoContentTypes);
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
                var inner = group.Conditions.Present();
                Add(field, group.Conditions.HasGap(), ProcedureFaultKind.NoValue);
                Add(field, inner.Length == 0, ProcedureFaultKind.EmptyCondition);
                foreach (var part in inner)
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
        var isUnknown = comparison is NumberCondition number && !Enum.IsDefined(number.Comparison);
        Add(field, isUnknown, ProcedureFaultKind.UnknownComparison);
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
            (NumberCondition or OutsideExpectedCondition, NumberField or ScoreField) => true,
            _ => false,
        };
        Add(field, !fits, ProcedureFaultKind.ConditionDoesNotFit);
        var optionIsMissing = comparison is OptionCondition chosen
            && fields[target] is ChoiceField choice
            && !OptionIdsOf(choice).Contains(chosen.OptionId);
        Add(field, optionIsMissing, ProcedureFaultKind.ConditionOnUnknownOption);
        var neverHolds = NumberScale.Of(fields[target]) is { HasSoundPrecision: true, HasSoundLimits: true } scale
            && !scale.CanHold(comparison);
        Add(field, neverHolds, ProcedureFaultKind.ConditionNeverHolds);
    }

    /// <summary>Many conditions can ask for the options of one field, so the ids are collected once.</summary>
    private HashSet<Guid> OptionIdsOf(ChoiceField field)
    {
        if (!optionIds.TryGetValue(field.Id, out var ids))
        {
            ids = [.. field.Options.Present().Select(option => option.Id)];
            optionIds.Add(field.Id, ids);
        }

        return ids;
    }

    private void CheckLoops()
    {
        var steps = references.Distinct().ToLookup(reference => reference.From, reference => reference.To);
        foreach (var field in fields)
        {
            Add(field, !Loops.Find(steps, field.Id).IsEmpty, ProcedureFaultKind.ConditionLoop);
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

    /// <summary>
    /// A person follows the address, so it has to be what it looks like: complete, without a name in front of the host, and
    /// in visible ASCII. Other letters can look like a slash or like another host. A browser writes them in ASCII itself.
    /// </summary>
    private static bool IsWebAddress(string address) =>
        address.StartsWith(AddressStart, StringComparison.OrdinalIgnoreCase)
        && address.All(letter => letter is > ' ' and <= '~' and not '\\')
        && !address[AddressStart.Length..].Split('/', '?', '#')[0].Contains('@')
        && Uri.TryCreate(address, UriKind.Absolute, out var parsed)
        && parsed.Scheme == Uri.UriSchemeHttps
        && parsed.Host.Length > 0;

    /// <summary>For a text that has to be there.</summary>
    private static IEnumerable<ProcedureFaultKind> TextFaults(string? text, int longest)
    {
        if (text is null)
        {
            return [ProcedureFaultKind.NoValue];
        }

        return string.IsNullOrWhiteSpace(text)
            ? ContentFaults(text, longest).Prepend(ProcedureFaultKind.NoText)
            : ContentFaults(text, longest);
    }

    private static IEnumerable<ProcedureFaultKind> ContentFaults(string text, int longest)
    {
        if (text.Length > longest)
        {
            yield return ProcedureFaultKind.TextTooLong;
        }

        if (text.Contains(ProcedureLimits.ForbiddenCharacter, StringComparison.Ordinal))
        {
            yield return ProcedureFaultKind.ForbiddenCharacter;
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
