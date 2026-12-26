using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// The storage format of a definition. Whatever the reader does not know is refused, because a rule that is skipped in
/// silence would let wrong work pass. The reader takes a draft with faults, as long as its form is right.
/// </summary>
public static class ProcedureJson
{
    /// <summary>A change that older data does not fit needs the next number and a reader for the old one.</summary>
    public const int Format = 1;

    /// <summary>PostgreSQL puts a space after each colon and comma of `jsonb`, so the text comes back longer.</summary>
    private const int LongestStored = 2 * ProcedureLimits.LongestDefinition;

    /// <summary>A definition with the deepest allowed condition needs 14 levels.</summary>
    private const int DeepestJson = 32;

    private const string FormatProperty = "format";

    private static readonly JsonSerializerOptions Options =
        Create(
            DeepestJson, new ExactEnumConverter<ProcedurePhase>(), new ExactEnumConverter<NumberComparison>(),
            new ExactEnumConverter<Role>());

    /// <summary>
    /// Reads the body of a request that holds a definition or answers. It refuses what the stored form refuses, also unknown
    /// properties, and takes the names of the enums as the rest of the interface does.
    /// </summary>
    private static readonly JsonSerializerOptions RequestOptions =
        Create(DeepestJson + 1, new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowDuplicateProperties = false,
        MaxDepth = DeepestJson,
    };

    /// <summary>A draft can be stored with all other faults, so that a person can go on with it later.</summary>
    private static readonly HashSet<ProcedureFaultKind> StorageFaults =
    [
        ProcedureFaultKind.NoValue,
        ProcedureFaultKind.ForbiddenCharacter,
        ProcedureFaultKind.UnknownPhase,
        ProcedureFaultKind.UnknownRole,
        ProcedureFaultKind.UnknownComparison,
        ProcedureFaultKind.ConditionTooDeep,

        // The check looks no further after these, so one of the others can hide behind them.
        ProcedureFaultKind.ConditionTooLarge,
        ProcedureFaultKind.TooManySections,
        ProcedureFaultKind.TooManyFields,
        ProcedureFaultKind.TooManyOptions,
    ];

    /// <param name="definition">A draft, or a definition without faults.</param>
    /// <param name="json">The text when there is no such fault. <see cref="Read"/> always takes it back.</param>
    /// <param name="faults">What keeps the definition from being stored. Its other faults are not named here.</param>
    public static bool TryWrite(
        ProcedureDefinition definition,
        [NotNullWhen(true)] out string? json,
        out ImmutableArray<ProcedureFault> faults) =>
        TryWrite(definition, ProcedureCheck.FindFaults(definition), out json, out faults);

    /// <summary>For a caller that has the faults of <see cref="ProcedureCheck"/> already.</summary>
    internal static bool TryWrite(
        ProcedureDefinition definition,
        ImmutableArray<ProcedureFault> found,
        [NotNullWhen(true)] out string? json,
        out ImmutableArray<ProcedureFault> faults)
    {
        json = null;
        faults = [.. found.Where(fault => StorageFaults.Contains(fault.Kind))];
        if (!faults.IsEmpty)
        {
            return false;
        }

        var text = Serialize(definition);
        if (text.Length > ProcedureLimits.LongestDefinition)
        {
            faults = [new ProcedureFault(ProcedureFaultKind.TooLarge)];
            return false;
        }

        json = text;
        return true;
    }

    /// <summary>Needs no check, because there is no such object with a fault.</summary>
    public static string Write(CheckedProcedure procedure)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        return Serialize(procedure.Definition);
    }

    /// <exception cref="JsonException">The text is too long, is not of this format, or holds something unknown.</exception>
    public static ProcedureDefinition Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (json.Length > LongestStored)
        {
            throw new JsonException("The definition is too long.");
        }

        using var document = JsonDocument.Parse(json, DocumentOptions);
        var root = document.RootElement;
        if (!HasKnownFormat(root))
        {
            throw new JsonException("The format of the definition is not known.");
        }

        if (HasNullInList(root))
        {
            throw new JsonException("A list of the definition holds an empty item.");
        }

        try
        {
            var stored = root.Deserialize<StoredDefinition>(Options)!;
            return new ProcedureDefinition
            {
                Sections = stored.Sections,
                LastControlProcedureId = stored.LastControlProcedureId,
            };
        }
        catch (NotSupportedException exception)
        {
            // The serializer says it this way when a field or a condition names no type at all.
            throw new JsonException("A field or a condition has no type.", exception);
        }
    }

    /// <summary>Reads the body of a request. Throws a <see cref="JsonException"/> for everything that does not fit.</summary>
    public static async Task<T> ReadRequestAsync<T>(Stream body, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(body, RequestOptions, cancellationToken)
                ?? throw new JsonException("The body is empty.");
        }
        catch (NotSupportedException exception)
        {
            throw new JsonException("A field, a condition or an answer has no type.", exception);
        }
    }

    /// <summary>The stored form of an answer that the evaluator found right.</summary>
    public static string WriteAnswer(ProcedureAnswer answer) => JsonSerializer.Serialize(answer, Options);

    public static ProcedureAnswer ReadAnswer(string json) =>
        JsonSerializer.Deserialize<ProcedureAnswer>(json, Options) ?? throw new JsonException("The answer is empty.");

    private static string Serialize(ProcedureDefinition definition) =>
        JsonSerializer.Serialize(new StoredDefinition(Format, definition.Sections, definition.LastControlProcedureId), Options);

    private static bool HasKnownFormat(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty(FormatProperty, out var format)
        && format.ValueKind == JsonValueKind.Number
        && format.TryGetInt32(out var number)
        && number == Format;

    /// <summary>The serializer refuses `null` for a property that needs a value, but not for an item of a list.</summary>
    private static bool HasNullInList(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().Any(property => HasNullInList(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().Any(
            item => item.ValueKind == JsonValueKind.Null || HasNullInList(item)),
        _ => false,
    };

    private static JsonSerializerOptions Create(int deepest, params JsonConverter[] converters)
    {
        var options = new JsonSerializerOptions(JsonSerializerOptions.Strict)
        {
            // `jsonb` sorts the properties, so the type does not come first when the text is read again.
            AllowOutOfOrderMetadataProperties = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            MaxDepth = deepest,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
        foreach (var converter in converters)
        {
            options.Converters.Add(converter);
        }

        return options;
    }

    /// <summary>A text from before the last control does not have it, and stays readable.</summary>
    private sealed record StoredDefinition(
        int Format, ImmutableArray<ProcedureSection> Sections, Guid? LastControlProcedureId = null);
}
