using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// One form that ships with the application, the same for every organization. Nobody changes it while the application runs;
/// an organization works with a copy.
/// </summary>
/// <param name="Code">Never changes, and is never given to another form.</param>
/// <param name="Version">Counts up with each change of the form, also of a text.</param>
/// <param name="SubSector">A key of <see cref="GalleryMarks.SubSectors"/>.</param>
/// <param name="EquipmentKind">A key of <see cref="GalleryMarks.EquipmentKinds"/>.</param>
/// <param name="WorkKind">The key of a kind of work that every organization starts with.</param>
/// <param name="Texts">The form by language. The ids of the fields are the same in each one.</param>
public sealed record ReadyForm(
    string Code, int Version, BusinessSector Sector, string SubSector, string EquipmentKind, string WorkKind,
    IReadOnlyDictionary<string, ReadyFormText> Texts)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerOptions.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
    };

    /// <summary>The properties of a definition that hold a key of the texts instead of the text itself.</summary>
    private static readonly string[] TextProperties = ["title", "label", "instructions"];

    /// <summary>Reads the file of one form. The definition stands there once, and each language only brings its texts.</summary>
    /// <exception cref="InvalidDataException">A text is missing or not used, or the definition has faults.</exception>
    public static ReadyForm Read(Stream file)
    {
        var source = JsonSerializer.Deserialize<FormFile>(file, Options)
            ?? throw new InvalidDataException("The file of a ready form is empty.");
        return new ReadyForm(
            source.Code, source.Version, source.Sector, source.SubSector, source.EquipmentKind, source.WorkKind,
            source.Texts.ToDictionary(
                text => text.Key, text => Translate(source, text.Key, text.Value), StringComparer.Ordinal));
    }

    private static ReadyFormText Translate(FormFile source, string language, FileText text)
    {
        var definition = source.Definition.DeepClone();
        var used = new HashSet<string>(StringComparer.Ordinal);
        Fill(definition, key =>
        {
            used.Add(key);
            return text.Labels.TryGetValue(key, out var label)
                ? label
                : throw new InvalidDataException($"The form {source.Code} has no text {key} in {language}.");
        });
        if (text.Labels.Keys.FirstOrDefault(key => !used.Contains(key)) is { } unused)
        {
            throw new InvalidDataException($"The form {source.Code} does not use the text {unused} in {language}.");
        }

        return CheckedProcedure.TryCreate(ProcedureJson.Read(definition.ToJsonString()), out var procedure, out var faults)
            ? new ReadyFormText(text.Title, text.Description, procedure)
            : throw new InvalidDataException($"The form {source.Code} has the fault {faults[0].Kind} in {language}.");
    }

    private static void Fill(JsonNode? node, Func<string, string> textOf)
    {
        if (node is JsonArray list)
        {
            foreach (var item in list)
            {
                Fill(item, textOf);
            }
        }
        else if (node is JsonObject item)
        {
            foreach (var (name, value) in item.ToArray())
            {
                if (TextProperties.Contains(name))
                {
                    item[name] = textOf(value!.GetValue<string>());
                }
                else
                {
                    Fill(value, textOf);
                }
            }
        }
    }

    private sealed record FormFile(
        string Code, int Version, BusinessSector Sector, string SubSector, string EquipmentKind, string WorkKind,
        JsonObject Definition, Dictionary<string, FileText> Texts);

    private sealed record FileText(string Title, string Description, Dictionary<string, string> Labels);
}

/// <summary>A ready form in one language.</summary>
public sealed record ReadyFormText(string Title, string Description, CheckedProcedure Procedure);
