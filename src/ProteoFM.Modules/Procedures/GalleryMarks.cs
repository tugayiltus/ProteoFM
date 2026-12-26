using System.Text.Json;

namespace ProteoFM.Modules.Procedures;

/// <summary>The names of the marks that only the ready forms have. Each key has a name by language.</summary>
public sealed record GalleryMarks(
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> SubSectors,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> EquipmentKinds)
{
    private const string ResourceName = "ProteoFM.Modules.Procedures.gallery-marks-texts.json";

    public static GalleryMarks All { get; } = Load();

    private static GalleryMarks Load()
    {
        using var stream = typeof(GalleryMarks).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<GalleryMarks>(stream, JsonSerializerOptions.Web)!;
    }
}
