using ProteoFM.Modules.Platform;

namespace ProteoFM.Api;

/// <summary>The language that a browser asks for.</summary>
internal static class BrowserLanguage
{
    /// <returns>The supported language that the browser prefers most, always from the fixed list, or null.</returns>
    public static string? Read(HttpRequest request) =>
        request.GetTypedHeaders().AcceptLanguage
            .Where(wish => wish.Quality != 0)
            .OrderByDescending(wish => wish.Quality ?? 1)
            .Select(wish => Languages.Find(wish.Value.Value))
            .FirstOrDefault(language => language is not null);
}
