using System.Globalization;
using System.Text;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Procedures;

/// <summary>The ready forms of this version of the application.</summary>
public sealed class ProcedureGallery(IEnumerable<ReadyForm> forms)
{
    private const string ResourcePrefix = "ProteoFM.Modules.Procedures.Gallery.";

    /// <summary>Shorter words, such as articles, stand in too many titles to suggest anything.</summary>
    private const int ShortestWord = 3;

    /// <summary>From this length on, a word also matches a longer one that starts with it.</summary>
    private const int ShortestStem = 4;

    private readonly Dictionary<string, ReadyForm> _forms = forms.ToDictionary(form => form.Code, StringComparer.Ordinal);

    public IReadOnlyCollection<ReadyForm> Forms => _forms.Values;

    /// <summary>Reads the forms that ship with the application.</summary>
    public static ProcedureGallery Load()
    {
        var assembly = typeof(ProcedureGallery).Assembly;
        return new ProcedureGallery(assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .Select(name =>
            {
                using var file = assembly.GetManifestResourceStream(name)!;
                return ReadyForm.Read(file);
            }));
    }

    public ReadyForm Get(string code) =>
        _forms.GetValueOrDefault(code) ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    public static GalleryItem Describe(ReadyForm form, string language)
    {
        ArgumentNullException.ThrowIfNull(form);
        var text = form.Texts[language];
        return new GalleryItem(
            form.Code, form.Version, form.Sector,
            new GalleryMark(form.SubSector, GalleryMarks.All.SubSectors[form.SubSector][language]),
            new GalleryMark(form.EquipmentKind, GalleryMarks.All.EquipmentKinds[form.EquipmentKind][language]),
            form.WorkKind, text.Title, text.Description);
    }

    public Page<GalleryItem> List(GalleryFilter filter, string language, PageRequest page)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        var byTitle = StringComparer.Create(CultureInfo.GetCultureInfo(language), ignoreCase: true);
        var found = _forms.Values
            .Where(form => (filter.Sector is null || form.Sector == filter.Sector)
                && (string.IsNullOrWhiteSpace(filter.SubSector) || form.SubSector == filter.SubSector)
                && (string.IsNullOrWhiteSpace(filter.EquipmentKind) || form.EquipmentKind == filter.EquipmentKind)
                && (string.IsNullOrWhiteSpace(filter.WorkKind) || form.WorkKind == filter.WorkKind))
            .Select(form => Describe(form, language))
            .Where(item => Matches(item, filter.Search))
            .OrderBy(item => item.Title, byTitle).ThenBy(item => item.Code, StringComparer.Ordinal).ToList();
        if (!string.IsNullOrWhiteSpace(filter.SuggestFor))
        {
            found = Suggest(found, filter.SuggestFor);
        }

        return new Page<GalleryItem>([.. found.Skip(page.Offset).Take(page.Size)], found.Count);
    }

    private static bool Matches(GalleryItem item, string? search)
    {
        var text = Fold($"{item.Title} {item.Description} {item.Code} {item.SubSector.Name} {item.EquipmentKind.Name}");
        return Fold(search ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => text.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>
    /// Counts how many words of the title a form shares. A word that few forms have says more, so "pump check" brings the
    /// pumps before all other checks.
    /// </summary>
    private static List<GalleryItem> Suggest(List<GalleryItem> items, string title)
    {
        var weights = items.ToDictionary(item => item.Code, _ => 0d);
        foreach (var word in WordsOf(title))
        {
            var sharing = items.Where(item =>
                WordsOf($"{item.Title} {item.SubSector.Name} {item.EquipmentKind.Name}").Any(other => IsSame(word, other)))
                .ToList();
            sharing.ForEach(item => weights[item.Code] += 1d / sharing.Count);
        }

        return [.. items.Where(item => weights[item.Code] > 0).OrderByDescending(item => weights[item.Code])];
    }

    private static bool IsSame(string one, string other) =>
        one == other
        || (Math.Min(one.Length, other.Length) >= ShortestStem
            && (one.StartsWith(other, StringComparison.Ordinal) || other.StartsWith(one, StringComparison.Ordinal)));

    private static HashSet<string> WordsOf(string text) =>
        [.. new string([.. Fold(text).Select(letter => char.IsLetterOrDigit(letter) ? letter : ' ')])
            .Split(' ').Where(word => word.Length >= ShortestWord)];

    /// <summary>Makes the text comparable without upper case and accents, also for the two letters i of Turkish.</summary>
    private static string Fold(string text)
    {
        var plain = text.Normalize(NormalizationForm.FormD)
            .Where(letter => CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark);
        return new string([.. plain]).ToLowerInvariant()
            .Replace(SearchPattern.DotlessI, "i", StringComparison.Ordinal);
    }
}
