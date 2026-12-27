using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Translations;

/// <summary>Knows the names of the organization that a translation has to leave alone.</summary>
public sealed class TranslationProtection(ProteoDbContext context)
{
    /// <summary>Shorter names would match inside ordinary sentences.</summary>
    private const int ShortestName = 3;

    /// <returns>The protected form of each field.</returns>
    internal async Task<IReadOnlyDictionary<string, ProtectedText>> ProtectAsync(
        SourcePart part, string language, IReadOnlyList<GlossaryTerm> terms, CancellationToken cancellationToken)
    {
        var text = string.Join('\n', part.Texts.Values);
        var names = await FindNamesAsync(text, cancellationToken);
        var words = terms.Select(term => KeyValuePair.Create(term.Term, term.Texts.GetValueOrDefault(language, term.Term))).ToList();
        return part.Texts.ToDictionary(field => field.Key, field => new ProtectedText(field.Value, names, words));
    }

    /// <summary>The names of people, facilities, locations and assets that stand in the text.</summary>
    private async Task<List<string>> FindNamesAsync(string text, CancellationToken cancellationToken) =>
        await context.Assets.Select(row => row.Name)
            .Concat(context.Assets.Select(row => row.Code))
            .Concat(context.Locations.Select(row => row.Name))
            .Concat(context.Locations.Select(row => row.Code))
            .Concat(context.Facilities.Select(row => row.Name))
            .Concat(context.MemberProfiles.Select(row => row.DisplayName))
            .Where(name => name.Length >= ShortestName && text.Contains(name))
            .Distinct().ToListAsync(cancellationToken);
}
