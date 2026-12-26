namespace ProteoFM.Modules.Platform;

/// <summary>The languages of the interface. A language from outside counts only when it is in this list.</summary>
public static class Languages
{
    /// <summary>The language when neither the person, the browser nor the organization names one.</summary>
    public const string Default = "tr";

    private static readonly HashSet<string> Supported = ["en", "tr", "de", "fr", "es"];

    public static bool IsSupported(string name) => Supported.Contains(name);

    /// <summary>The first wish that is supported, in the order of their weight.</summary>
    public static string Choose(params ReadOnlySpan<string?> wishes)
    {
        foreach (var wish in wishes)
        {
            if (wish is not null && Supported.TryGetValue(wish, out var known))
            {
                return known;
            }
        }

        return Default;
    }

    /// <summary>The supported language of a tag such as <c>de-AT</c>, or null.</summary>
    public static string? Find(string? tag) =>
        tag is not null && Supported.TryGetValue(tag.Split('-')[0].ToLowerInvariant(), out var known) ? known : null;
}
