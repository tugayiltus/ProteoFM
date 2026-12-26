using System.Text.Json;

namespace ProteoFM.Modules.Trials;

public sealed record SampleWorkText(string Title, string Description);

/// <summary>The words of the samples in one language. They are written for this product.</summary>
/// <param name="Assets">In the order of <see cref="SampleSetService"/>, like the work.</param>
public sealed record SampleTexts(
    string Facility, string Building, string Room, string Category, IReadOnlyList<string> Assets,
    IReadOnlyList<SampleWorkText> Work)
{
    private const string ResourceName = "ProteoFM.Modules.Trials.sample-texts.json";

    /// <summary>The texts by language.</summary>
    public static IReadOnlyDictionary<string, SampleTexts> Languages { get; } = Load();

    private static Dictionary<string, SampleTexts> Load()
    {
        using var stream = typeof(SampleTexts).Assembly.GetManifestResourceStream(ResourceName)!;
        return JsonSerializer.Deserialize<Dictionary<string, SampleTexts>>(stream, JsonSerializerOptions.Web)!;
    }
}
